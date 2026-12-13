using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux X11 ICCCM <c>CLIPBOARD</c> implementation storing clipboard text locally,
/// asserting X11 <c>CLIPBOARD</c> selection ownership via <see cref="X11Native.XSetSelectionOwner"/>,
/// responding to <c>SelectionRequest</c> (<c>TARGETS</c>, <c>UTF8_STRING</c>, <c>STRING</c>, <c>TEXT</c>),
/// and gracefully falling back to thread-safe in-memory storage when disconnected (<see cref="IntPtr.Zero"/>)
/// or running on a non-Linux host.
/// </summary>
public sealed class X11Clipboard : IMacClipboard
{
    private const int ExternalSelectionTimeoutMs = 150;
    private const int ExternalSelectionPollDelayMs = 2;

    private readonly object _sync = new();
    private readonly IntPtr _display;
    private readonly IntPtr _window;
    private readonly InMemoryClipboard _local = new();

    private bool _atomsInitialized;
    private IntPtr _clipboardAtom;
    private IntPtr _targetsAtom;
    private IntPtr _utf8StringAtom;
    private IntPtr _stringAtom;
    private IntPtr _textAtom;
    private IntPtr _transferPropertyAtom;
    private bool _ownsSelection;

    /// <summary>
    /// Initializes an offline in-memory <see cref="X11Clipboard"/> (headless / test fallback).
    /// </summary>
    public X11Clipboard()
        : this(IntPtr.Zero, IntPtr.Zero)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="X11Clipboard"/> bound to the specified X11 display and window handles.
    /// When <paramref name="display"/> or <paramref name="window"/> is <see cref="IntPtr.Zero"/>,
    /// all operations gracefully fall back to thread-safe in-memory storage.
    /// </summary>
    public X11Clipboard(IntPtr display, IntPtr window)
    {
        _display = display;
        _window = window;
    }

    /// <summary>
    /// Gets a value indicating whether this clipboard is actively attached to a Linux X11 display and window.
    /// </summary>
    public bool IsConnected => PlatformInfo.IsLinux && _display != IntPtr.Zero && _window != IntPtr.Zero;

    /// <inheritdoc />
    public string? GetText()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.GetText();

            try
            {
                EnsureAtomsInitialized();
                if (_ownsSelection || _clipboardAtom == IntPtr.Zero)
                    return _local.GetText();

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == IntPtr.Zero || owner == _window)
                    return _local.GetText();

                if (_utf8StringAtom != IntPtr.Zero)
                {
                    string? utf8 = RequestExternalSelection(_utf8StringAtom, decodeUtf8: true);
                    if (utf8 != null)
                        return utf8;
                }

                if (_stringAtom != IntPtr.Zero)
                {
                    string? latin1 = RequestExternalSelection(_stringAtom, decodeUtf8: false);
                    if (latin1 != null)
                        return latin1;
                }

                return _local.GetText();
            }
            catch
            {
                return _local.GetText();
            }
        }
    }

    /// <inheritdoc />
    public void SetText(string text)
    {
        string safeText = text ?? string.Empty;

        lock (_sync)
        {
            _local.SetText(safeText);

            if (!IsConnected)
                return;

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero)
                    return;

                X11Native.XSetSelectionOwner(_display, _clipboardAtom, _window, new IntPtr(X11Native.CurrentTime));
                X11Native.XFlush(_display);
                _ownsSelection = X11Native.XGetSelectionOwner(_display, _clipboardAtom) == _window;
            }
            catch
            {
                _ownsSelection = false;
            }
        }
    }

    /// <inheritdoc />
    public bool ContainsText()
    {
        lock (_sync)
        {
            if (!IsConnected || _ownsSelection)
                return _local.ContainsText();

            return !string.IsNullOrEmpty(GetText());
        }
    }

    /// <inheritdoc />
    public void Clear()
    {
        lock (_sync)
        {
            _local.Clear();

            if (!IsConnected)
                return;

            try
            {
                if (_ownsSelection && _clipboardAtom != IntPtr.Zero)
                {
                    X11Native.XSetSelectionOwner(_display, _clipboardAtom, IntPtr.Zero, new IntPtr(X11Native.CurrentTime));
                    X11Native.XFlush(_display);
                }
            }
            catch
            {
                // Ignore X11 teardown errors.
            }
            finally
            {
                _ownsSelection = false;
            }
        }
    }

    /// <summary>
    /// Processes an incoming X11 <c>SelectionRequest</c> event for <c>TARGETS</c>, <c>UTF8_STRING</c>,
    /// <c>STRING</c>, or <c>TEXT</c> and sends the corresponding ICCCM <c>SelectionNotify</c> reply.
    /// </summary>
    public void HandleSelectionRequest(ref X11Native.XSelectionRequestEvent request)
    {
        if (!IsConnected)
            return;

        lock (_sync)
        {
            try
            {
                EnsureAtomsInitialized();

                var notify = new X11Native.XEvent();
                notify.SelectionEvent = new X11Native.XSelectionEvent
                {
                    type = X11Native.SelectionNotify,
                    display = request.display != IntPtr.Zero ? request.display : _display,
                    requestor = request.requestor,
                    selection = request.selection,
                    target = request.target,
                    property = IntPtr.Zero,
                    time = request.time
                };

                IntPtr targetProperty = request.property != IntPtr.Zero ? request.property : request.target;

                if (_clipboardAtom != IntPtr.Zero &&
                    request.selection == _clipboardAtom &&
                    request.requestor != IntPtr.Zero &&
                    targetProperty != IntPtr.Zero)
                {
                    if (request.target == _targetsAtom && _targetsAtom != IntPtr.Zero)
                    {
                        if (WriteSupportedTargets(request.requestor, targetProperty))
                            notify.SelectionEvent.property = targetProperty;
                    }
                    else if (request.target == _utf8StringAtom ||
                             request.target == _stringAtom ||
                             request.target == _textAtom)
                    {
                        string? text = _local.GetText();
                        if (text != null)
                        {
                            bool useLatin1 = request.target == _stringAtom;
                            byte[] payload = useLatin1 ? EncodeLatin1(text) : Encoding.UTF8.GetBytes(text);
                            IntPtr propertyType = useLatin1
                                ? _stringAtom
                                : (_utf8StringAtom != IntPtr.Zero ? _utf8StringAtom : _stringAtom);

                            if (WriteTextProperty(request.requestor, targetProperty, propertyType, payload))
                                notify.SelectionEvent.property = targetProperty;
                        }
                    }
                }

                if (request.requestor != IntPtr.Zero)
                {
                    X11Native.XSendEvent(_display, request.requestor, false, IntPtr.Zero, ref notify);
                    X11Native.XFlush(_display);
                }
            }
            catch
            {
                // Ignore malformed external X11 selection requests.
            }
        }
    }

    /// <summary>
    /// Processes an incoming X11 <c>SelectionClear</c> event when another application takes <c>CLIPBOARD</c> ownership.
    /// </summary>
    public void HandleSelectionClear(ref X11Native.XSelectionClearEvent clearEvent)
    {
        lock (_sync)
        {
            if (_clipboardAtom == IntPtr.Zero || clearEvent.selection == _clipboardAtom)
                _ownsSelection = false;
        }
    }

    internal void ReleaseSelectionIfOwned()
    {
        lock (_sync)
        {
            if (!IsConnected || !_ownsSelection)
                return;

            try
            {
                if (_clipboardAtom != IntPtr.Zero)
                {
                    X11Native.XSetSelectionOwner(_display, _clipboardAtom, IntPtr.Zero, new IntPtr(X11Native.CurrentTime));
                    X11Native.XFlush(_display);
                }
            }
            catch
            {
                // Ignore teardown failure.
            }
            finally
            {
                _ownsSelection = false;
            }
        }
    }

    private void EnsureAtomsInitialized()
    {
        if (_atomsInitialized || !IsConnected)
            return;

        _clipboardAtom = X11Native.XInternAtom(_display, "CLIPBOARD", false);
        _targetsAtom = X11Native.XInternAtom(_display, "TARGETS", false);
        _utf8StringAtom = X11Native.XInternAtom(_display, "UTF8_STRING", false);
        _stringAtom = new IntPtr(X11Native.XA_STRING);
        _textAtom = X11Native.XInternAtom(_display, "TEXT", false);
        _transferPropertyAtom = X11Native.XInternAtom(_display, "MACUI_CLIPBOARD_DATA", false);
        _atomsInitialized = true;
    }

    private bool WriteSupportedTargets(IntPtr requestor, IntPtr property)
    {
        var targets = new List<IntPtr>(4);
        if (_targetsAtom != IntPtr.Zero) targets.Add(_targetsAtom);
        if (_utf8StringAtom != IntPtr.Zero) targets.Add(_utf8StringAtom);
        if (_stringAtom != IntPtr.Zero) targets.Add(_stringAtom);
        if (_textAtom != IntPtr.Zero) targets.Add(_textAtom);

        if (targets.Count == 0)
            return false;

        IntPtr[] atomArray = targets.ToArray();
        IntPtr mem = Marshal.AllocHGlobal(atomArray.Length * IntPtr.Size);
        try
        {
            Marshal.Copy(atomArray, 0, mem, atomArray.Length);
            X11Native.XChangeProperty(
                _display,
                requestor,
                property,
                new IntPtr(X11Native.XA_ATOM),
                32,
                X11Native.PropModeReplace,
                mem,
                atomArray.Length);
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }
    }

    private bool WriteTextProperty(IntPtr requestor, IntPtr property, IntPtr typeAtom, byte[] payload)
    {
        IntPtr mem = IntPtr.Zero;
        try
        {
            if (payload.Length > 0)
            {
                mem = Marshal.AllocHGlobal(payload.Length);
                Marshal.Copy(payload, 0, mem, payload.Length);
            }

            X11Native.XChangeProperty(
                _display,
                requestor,
                property,
                typeAtom,
                8,
                X11Native.PropModeReplace,
                mem,
                payload.Length);
            return true;
        }
        finally
        {
            if (mem != IntPtr.Zero)
                Marshal.FreeHGlobal(mem);
        }
    }

    private string? RequestExternalSelection(IntPtr targetAtom, bool decodeUtf8)
    {
        if (_transferPropertyAtom == IntPtr.Zero)
            return null;

        X11Native.XDeleteProperty(_display, _window, _transferPropertyAtom);
        X11Native.XConvertSelection(
            _display,
            _clipboardAtom,
            targetAtom,
            _transferPropertyAtom,
            _window,
            new IntPtr(X11Native.CurrentTime));
        X11Native.XFlush(_display);

        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < ExternalSelectionTimeoutMs)
        {
            if (X11Native.XCheckTypedWindowEvent(_display, _window, X11Native.SelectionNotify, out X11Native.XEvent ev))
            {
                if (ev.SelectionEvent.property == IntPtr.Zero)
                    return null;

                return ReadSelectionProperty(ev.SelectionEvent.property, decodeUtf8);
            }

            Thread.Sleep(ExternalSelectionPollDelayMs);
        }

        return null;
    }

    private string? ReadSelectionProperty(IntPtr property, bool decodeUtf8)
    {
        int status = X11Native.XGetWindowProperty(
            _display,
            _window,
            property,
            IntPtr.Zero,
            new IntPtr(1024 * 1024),
            true,
            IntPtr.Zero,
            out _,
            out int actualFormat,
            out IntPtr nitems,
            out _,
            out IntPtr propData);

        if (status != 0 || propData == IntPtr.Zero)
            return null;

        try
        {
            if (actualFormat != 8)
                return null;

            long itemCount = nitems.ToInt64();
            if (itemCount <= 0)
                return string.Empty;

            int byteLength = (int)Math.Min(int.MaxValue, itemCount);
            byte[] buffer = new byte[byteLength];
            Marshal.Copy(propData, buffer, 0, byteLength);
            return decodeUtf8 ? Encoding.UTF8.GetString(buffer, 0, byteLength) : DecodeLatin1(buffer, byteLength);
        }
        finally
        {
            X11Native.XFree(propData);
        }
    }

    private static byte[] EncodeLatin1(string text)
    {
        byte[] bytes = new byte[text.Length];
        for (int i = 0; i < text.Length; i++)
        {
            char ch = text[i];
            bytes[i] = ch <= 0xFF ? (byte)ch : (byte)'?';
        }
        return bytes;
    }

    private static string DecodeLatin1(byte[] bytes, int length)
    {
        if (length <= 0)
            return string.Empty;

        char[] chars = new char[length];
        for (int i = 0; i < length; i++)
            chars[i] = (char)bytes[i];

        return new string(chars);
    }
}
