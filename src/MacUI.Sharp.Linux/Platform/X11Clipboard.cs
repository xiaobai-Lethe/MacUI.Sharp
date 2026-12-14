using System.Diagnostics;
using System.IO;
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
    private const int IncrChunkTimeoutMs = 1000;
    private const int IncrTotalTimeoutMs = 5000;
    private const int MaxTransferBytes = 16 * 1024 * 1024;
    private const int PropertyReadWords = 1024 * 1024; // 4 MiB in 32-bit units
    private const int PropertyNotify = 28;
    private const int PropertyNewValue = 0;

#pragma warning disable CS0649 // Populated from native Xlib XEvent memory
    [StructLayout(LayoutKind.Sequential)]
    private struct XPropertyEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public IntPtr atom;
        public IntPtr time;
        public int state;
    }
#pragma warning restore CS0649

    [DllImport(X11Native.LibX11, EntryPoint = "XPutBackEvent")]
    private static extern int XPutBackEvent(IntPtr display, ref X11Native.XEvent ev);

    [DllImport(X11Native.LibX11, EntryPoint = "XSelectInput")]
    private static extern int XSelectInput(IntPtr display, IntPtr window, IntPtr eventMask);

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
    private IntPtr _incrAtom;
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
                if (_clipboardAtom == IntPtr.Zero)
                    return null;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.GetText();
                }

                // Do NOT return stale _local text when CLIPBOARD is unowned (owner == 0)
                // or owned by another application holding non-text content (e.g. an image).
                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return null;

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

                return null;
            }
            catch
            {
                return null;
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
            if (!IsConnected)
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
        _incrAtom = X11Native.XInternAtom(_display, "INCR", false);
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

        List<X11Native.XEvent>? deferredEvents = null;
        var timer = Stopwatch.StartNew();

        try
        {
            while (timer.ElapsedMilliseconds < ExternalSelectionTimeoutMs)
            {
                while (X11Native.XCheckTypedWindowEvent(_display, _window, X11Native.SelectionNotify, out X11Native.XEvent ev))
                {
                    if (ev.SelectionEvent.selection == _clipboardAtom)
                    {
                        if (ev.SelectionEvent.property == IntPtr.Zero)
                            return null;

                        return ReadSelectionProperty(ev.SelectionEvent.property, decodeUtf8);
                    }

                    // Preserve SelectionNotify events belonging to other selections (e.g. XdndSelection)
                    // instead of consuming and dropping them.
                    deferredEvents ??= new List<X11Native.XEvent>(2);
                    deferredEvents.Add(ev);
                }

                Thread.Sleep(ExternalSelectionPollDelayMs);
            }

            return null;
        }
        finally
        {
            PutBackDeferredEvents(deferredEvents);
        }
    }

    private string? ReadSelectionProperty(IntPtr property, bool decodeUtf8)
    {
        int status = X11Native.XGetWindowProperty(
            _display,
            _window,
            property,
            IntPtr.Zero,
            new IntPtr(PropertyReadWords),
            false,
            IntPtr.Zero,
            out IntPtr actualType,
            out int actualFormat,
            out IntPtr nitems,
            out IntPtr bytesAfter,
            out IntPtr propData);

        if (status != 0)
            return null;

        if (_incrAtom != IntPtr.Zero && actualType == _incrAtom)
        {
            if (propData != IntPtr.Zero)
                X11Native.XFree(propData);

            return ReadIncrSelectionProperty(property, decodeUtf8);
        }

        try
        {
            if (actualType == IntPtr.Zero || actualFormat != 8)
                return null;

            long initialCount = nitems.ToInt64();
            long remainingBytes = bytesAfter.ToInt64();

            if (initialCount <= 0 && remainingBytes <= 0)
                return string.Empty;

            if (remainingBytes <= 0)
            {
                if (propData == IntPtr.Zero || initialCount > MaxTransferBytes)
                    return null;

                int byteLength = (int)initialCount;
                byte[] buffer = new byte[byteLength];
                Marshal.Copy(propData, buffer, 0, byteLength);
                return DecodeBuffer(buffer, 0, byteLength, decodeUtf8);
            }

            using var stream = new MemoryStream((int)Math.Min(MaxTransferBytes, Math.Max(4096L, initialCount + remainingBytes)));
            if (initialCount > 0)
            {
                if (propData == IntPtr.Zero || initialCount > MaxTransferBytes)
                    return null;

                int firstLen = (int)initialCount;
                byte[] firstChunk = new byte[firstLen];
                Marshal.Copy(propData, firstChunk, 0, firstLen);
                stream.Write(firstChunk, 0, firstLen);
            }

            if (propData != IntPtr.Zero)
            {
                X11Native.XFree(propData);
                propData = IntPtr.Zero;
            }

            if (initialCount < 4)
                return null;

            long wordOffset = initialCount / 4;
            while (remainingBytes > 0)
            {
                int nextStatus = X11Native.XGetWindowProperty(
                    _display,
                    _window,
                    property,
                    new IntPtr(wordOffset),
                    new IntPtr(PropertyReadWords),
                    false,
                    IntPtr.Zero,
                    out IntPtr nextType,
                    out int nextFormat,
                    out IntPtr nextItems,
                    out IntPtr nextBytesAfter,
                    out IntPtr nextData);

                if (nextStatus != 0)
                    return null;

                try
                {
                    if (nextType == IntPtr.Zero || nextFormat != 8)
                        return null;

                    long sliceCount = nextItems.ToInt64();
                    if (sliceCount <= 0)
                        break;

                    if (nextData == IntPtr.Zero || stream.Length + sliceCount > MaxTransferBytes)
                        return null;

                    int sliceLen = (int)sliceCount;
                    byte[] slice = new byte[sliceLen];
                    Marshal.Copy(nextData, slice, 0, sliceLen);
                    stream.Write(slice, 0, sliceLen);

                    remainingBytes = nextBytesAfter.ToInt64();
                    if (remainingBytes <= 0)
                        break;

                    if (sliceCount < 4)
                        return null;

                    wordOffset += sliceCount / 4;
                }
                finally
                {
                    if (nextData != IntPtr.Zero)
                        X11Native.XFree(nextData);
                }
            }

            return DecodeStream(stream, decodeUtf8);
        }
        finally
        {
            if (propData != IntPtr.Zero)
                X11Native.XFree(propData);

            X11Native.XDeleteProperty(_display, _window, property);
            X11Native.XFlush(_display);
        }
    }

    private string? ReadIncrSelectionProperty(IntPtr property, bool decodeUtf8)
    {
        bool modifiedEventMask = false;
        IntPtr previousEventMask = IntPtr.Zero;
        List<X11Native.XEvent>? deferredPropertyEvents = null;

        try
        {
            // Ensure PropertyChangeMask is enabled BEFORE deleting the INCR property so the first
            // PropertyNotify (PropertyNewValue) chunk from GTK/Qt/Chromium is never missed.
            if (X11Native.XGetWindowAttributes(_display, _window, out X11Native.XWindowAttributes attrs) != 0)
            {
                previousEventMask = attrs.your_event_mask;
                long currentMask = previousEventMask.ToInt64();
                if ((currentMask & X11Native.PropertyChangeMask) == 0)
                {
                    XSelectInput(_display, _window, new IntPtr(currentMask | X11Native.PropertyChangeMask));
                    modifiedEventMask = true;
                }
            }

            // ICCCM 2.7.2: deleting the INCR property signals the owner to send the first data chunk.
            X11Native.XDeleteProperty(_display, _window, property);
            X11Native.XFlush(_display);

            using var accumulated = new MemoryStream(64 * 1024);
            var totalTimer = Stopwatch.StartNew();
            var chunkTimer = Stopwatch.StartNew();

            while (totalTimer.ElapsedMilliseconds < IncrTotalTimeoutMs &&
                   chunkTimer.ElapsedMilliseconds < IncrChunkTimeoutMs)
            {
                while (X11Native.XCheckTypedWindowEvent(_display, _window, PropertyNotify, out X11Native.XEvent ev))
                {
                    XPropertyEvent propEv;
                    unsafe
                    {
                        propEv = *(XPropertyEvent*)&ev;
                    }

                    if (propEv.atom != property)
                    {
                        deferredPropertyEvents ??= new List<X11Native.XEvent>(2);
                        deferredPropertyEvents.Add(ev);
                        continue;
                    }

                    if (propEv.state != PropertyNewValue)
                        continue;

                    chunkTimer.Restart();

                    if (!TryAppendIncrChunk(property, accumulated, out int chunkBytesRead))
                        return null;

                    // ICCCM 2.7.2: a 0-length property terminates the incremental transfer.
                    if (chunkBytesRead == 0)
                        return DecodeStream(accumulated, decodeUtf8);
                }

                Thread.Sleep(ExternalSelectionPollDelayMs);
            }

            // Timed out waiting for INCR completion; delete property to cancel cleanly.
            X11Native.XDeleteProperty(_display, _window, property);
            X11Native.XFlush(_display);
            return null;
        }
        finally
        {
            if (modifiedEventMask)
            {
                try
                {
                    XSelectInput(_display, _window, previousEventMask);
                    X11Native.XFlush(_display);
                }
                catch
                {
                }
            }

            PutBackDeferredEvents(deferredPropertyEvents);
        }
    }

    private bool TryAppendIncrChunk(IntPtr property, MemoryStream accumulated, out int totalChunkBytes)
    {
        totalChunkBytes = 0;
        long wordOffset = 0;

        try
        {
            while (true)
            {
                int status = X11Native.XGetWindowProperty(
                    _display,
                    _window,
                    property,
                    new IntPtr(wordOffset),
                    new IntPtr(PropertyReadWords),
                    false,
                    IntPtr.Zero,
                    out IntPtr actualType,
                    out int actualFormat,
                    out IntPtr nitems,
                    out IntPtr bytesAfter,
                    out IntPtr propData);

                if (status != 0)
                    return false;

                try
                {
                    if (actualType == IntPtr.Zero)
                        return false;

                    long itemCount = nitems.ToInt64();
                    long remainingBytes = bytesAfter.ToInt64();

                    if (itemCount <= 0)
                    {
                        if (remainingBytes <= 0)
                            return true;

                        return false;
                    }

                    if (actualFormat != 8 || propData == IntPtr.Zero)
                        return false;

                    if (accumulated.Length + itemCount > MaxTransferBytes)
                        return false;

                    int byteLength = (int)itemCount;
                    byte[] chunk = new byte[byteLength];
                    Marshal.Copy(propData, chunk, 0, byteLength);
                    accumulated.Write(chunk, 0, byteLength);
                    totalChunkBytes += byteLength;

                    if (remainingBytes <= 0)
                        return true;

                    if (itemCount < 4)
                        return false;

                    wordOffset += itemCount / 4;
                }
                finally
                {
                    if (propData != IntPtr.Zero)
                        X11Native.XFree(propData);
                }
            }
        }
        finally
        {
            // Acknowledge receipt of the chunk (or completion terminator) by deleting the property.
            X11Native.XDeleteProperty(_display, _window, property);
            X11Native.XFlush(_display);
        }
    }

    private void PutBackDeferredEvents(List<X11Native.XEvent>? deferredEvents)
    {
        if (deferredEvents == null || deferredEvents.Count == 0)
            return;

        // XPutBackEvent prepends to the front of Xlib's event queue; push back in reverse order
        // to preserve the original FIFO ordering for Xdnd and other selection/property handlers.
        for (int i = deferredEvents.Count - 1; i >= 0; i--)
        {
            X11Native.XEvent putBack = deferredEvents[i];
            XPutBackEvent(_display, ref putBack);
        }
    }

    private static string DecodeStream(MemoryStream stream, bool decodeUtf8)
    {
        if (stream.Length == 0)
            return string.Empty;

        if (stream.TryGetBuffer(out ArraySegment<byte> segment) && segment.Array != null)
            return DecodeBuffer(segment.Array, segment.Offset, segment.Count, decodeUtf8);

        byte[] bytes = stream.ToArray();
        return DecodeBuffer(bytes, 0, bytes.Length, decodeUtf8);
    }

    private static string DecodeBuffer(byte[] bytes, int offset, int length, bool decodeUtf8)
    {
        if (length <= 0)
            return string.Empty;

        return decodeUtf8 ? Encoding.UTF8.GetString(bytes, offset, length) : DecodeLatin1(bytes, offset, length);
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

    private static string DecodeLatin1(byte[] bytes, int offset, int length)
    {
        if (length <= 0)
            return string.Empty;

        char[] chars = new char[length];
        for (int i = 0; i < length; i++)
            chars[i] = (char)bytes[offset + i];

        return new string(chars);
    }
}
