#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Implements native Linux Wayland IME text input via the <c>text-input-unstable-v3</c>
/// (<c>zwp_text_input_manager_v3</c> / <c>zwp_text_input_v3</c>) protocol with strict double-buffered
/// event accumulation applied atomically on <c>zwp_text_input_v3::done</c> and UTF-8/UTF-16 cursor offset translation.
/// Compatible with .NET Framework 4.8 and .NET 8-11 (including NativeAOT).
/// </summary>
public sealed class WaylandTextInputManager : IDisposable
{
    /// <summary>Wayland global interface name for the unstable v3 text-input manager.</summary>
    public const string GlobalInterfaceName = "zwp_text_input_manager_v3";

    private const uint SupportedManagerVersion = 1u;

    // zwp_text_input_manager_v3 request opcodes
    private const uint OpcodeManagerDestroy = 0u;
    private const uint OpcodeManagerGetTextInput = 1u;

    // zwp_text_input_v3 request opcodes
    private const uint OpcodeTextInputDestroy = 0u;
    private const uint OpcodeTextInputEnable = 1u;
    private const uint OpcodeTextInputDisable = 2u;
    private const uint OpcodeTextInputSetSurroundingText = 3u;
    private const uint OpcodeTextInputSetCursorRectangle = 6u;
    private const uint OpcodeTextInputCommit = 7u;

    // zwp_text_input_v3 surrounding_text wire protocol maximum payload length in UTF-8 bytes
    private const int MaxSurroundingTextUtf8Bytes = 4000;
    private const int SafeSurroundingWindowMaxChars = 1300;
    private const int ListenerEntryCount = 6;

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void TextInputEnterDelegate(IntPtr data, IntPtr textInput, IntPtr surface);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void TextInputLeaveDelegate(IntPtr data, IntPtr textInput, IntPtr surface);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void TextInputPreeditStringDelegate(IntPtr data, IntPtr textInput, IntPtr textPtr, int cursorBegin, int cursorEnd);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void TextInputCommitStringDelegate(IntPtr data, IntPtr textInput, IntPtr textPtr);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void TextInputDeleteSurroundingTextDelegate(IntPtr data, IntPtr textInput, uint beforeLength, uint afterLength);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void TextInputDoneDelegate(IntPtr data, IntPtr textInput, uint serial);
#endif

    private IntPtr _textInputManager;
    private IntPtr _textInput;
    private IntPtr _wlSeat;
    private IntPtr _targetSurface;
    private MacRect _lastCaretRect;
    private bool _hasActivePreedit;
    private bool _disposed;

    // Double-buffered zwp_text_input_v3 incoming state (applied atomically on done)
    private bool _hasPendingPreedit;
    private string? _pendingPreeditText;
    private int _pendingPreeditCursorBeginUtf8;
    private int _pendingPreeditCursorEndUtf8;
    private bool _hasPendingCommit;
    private string? _pendingCommitText;
    private bool _hasPendingDeleteSurrounding;
    private int _pendingDeleteBeforeUtf8;
    private int _pendingDeleteAfterUtf8;

#if NET8_0_OR_GREATER
    private GCHandle _selfHandle;
#else
    private GCHandle[]? _pinnedDelegateHandles;
    private IntPtr _textInputListenerTable;
#endif

    /// <summary>
    /// Gets a value indicating whether a live <c>zwp_text_input_v3</c> proxy has been created and attached to a seat.
    /// </summary>
    public bool IsSupported => _textInput != IntPtr.Zero;

    /// <summary>
    /// Gets a value indicating whether text input is currently enabled for the active input focus.
    /// </summary>
    public bool IsEnabled { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the compositor has entered this manager's target <c>wl_surface</c>
    /// via <c>zwp_text_input_v3::enter</c>.
    /// </summary>
    public bool IsSurfaceEntered { get; private set; }

    /// <summary>
    /// Gets the monotonically incremented count of <c>zwp_text_input_v3::commit</c> requests issued by this manager.
    /// </summary>
    public uint CommitSerial { get; private set; }

    /// <summary>
    /// Gets the serial received with the most recent <c>zwp_text_input_v3::done</c> event.
    /// </summary>
    public uint LastDoneSerial { get; private set; }

    /// <summary>
    /// Gets the currently active pre-edit composition string, or <see cref="string.Empty"/> when idle.
    /// </summary>
    public string ActivePreeditText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the UTF-16 start character offset of the active pre-edit cursor range within <see cref="ActivePreeditText"/>.
    /// </summary>
    public int ActivePreeditCursorBegin { get; private set; }

    /// <summary>
    /// Gets the UTF-16 end character offset of the active pre-edit cursor range within <see cref="ActivePreeditText"/>.
    /// </summary>
    public int ActivePreeditCursorEnd { get; private set; }

    /// <summary>
    /// Raised when double-buffered <c>zwp_text_input_v3</c> pre-edit composition state starts, updates, or ends.
    /// </summary>
    public event Action<MacImeCompositionEventArgs>? CompositionUpdated;

    /// <summary>
    /// Raised when a <c>zwp_text_input_v3::commit_string</c> payload is finalized on <c>done</c>.
    /// </summary>
    public event Action<MacTextInputEventArgs>? TextCommitted;

    /// <summary>
    /// Raised when a <c>zwp_text_input_v3::delete_surrounding_text</c> request is applied on <c>done</c>,
    /// carrying <c>(beforeLengthUtf8, afterLengthUtf8)</c> byte counts around the caret.
    /// </summary>
    public event Action<int, int>? DeleteSurroundingTextRequested;

    /// <summary>
    /// Binds the compositor's <c>zwp_text_input_manager_v3</c> global (version 1) from <c>wl_registry</c>.
    /// If a <c>wl_seat</c> was already supplied via <see cref="AttachSeat"/>, immediately creates the
    /// <c>zwp_text_input_v3</c> object and registers its listener.
    /// </summary>
    public void BindTextInputManager(IntPtr registry, uint globalName, uint version)
    {
        if (_disposed || !PlatformInfo.IsLinux || registry == IntPtr.Zero || _textInputManager != IntPtr.Zero)
            return;

        try
        {
            IntPtr managerIface = WaylandNative.ProtocolInterfaces.ZwpTextInputManagerV3;
            if (managerIface == IntPtr.Zero)
                return;

            uint bindVersion = version == 0u
                ? SupportedManagerVersion
                : Math.Min(version, SupportedManagerVersion);

            _textInputManager = WaylandNative.RegistryBind(registry, globalName, managerIface, bindVersion);
            if (_textInputManager != IntPtr.Zero && _wlSeat != IntPtr.Zero && _textInput == IntPtr.Zero)
            {
                TryCreateTextInput();
            }
        }
        catch
        {
            _textInputManager = IntPtr.Zero;
        }
    }

    /// <summary>
    /// Associates a Wayland <c>wl_seat</c> and target <c>wl_surface</c> with this manager, creating
    /// <c>zwp_text_input_v3</c> via <c>zwp_text_input_manager_v3::get_text_input</c> (opcode 1) and
    /// registering the double-buffered event listener when the manager global is bound.
    /// </summary>
    public void AttachSeat(IntPtr wlSeat, IntPtr targetSurface)
    {
        if (_disposed)
            return;

        _targetSurface = targetSurface;

        if (wlSeat == IntPtr.Zero)
        {
            DestroyTextInputProxyOnly();
            _wlSeat = IntPtr.Zero;
            IsSurfaceEntered = false;
            ResetPendingState();
            ClearActivePreeditAndEmitEndIfNeeded();
            return;
        }

        if (_textInput != IntPtr.Zero && _wlSeat == wlSeat)
            return;

        if (_textInput != IntPtr.Zero)
        {
            DestroyTextInputProxyOnly();
            IsSurfaceEntered = false;
            ResetPendingState();
        }

        _wlSeat = wlSeat;

        if (PlatformInfo.IsLinux && _textInputManager != IntPtr.Zero)
        {
            TryCreateTextInput();
        }
    }

    /// <summary>
    /// Enables text input for the active focused control, sending <c>enable</c> (opcode 1),
    /// <c>set_cursor_rectangle</c> (opcode 6), and <c>commit</c> (opcode 7), and incrementing <see cref="CommitSerial"/>.
    /// </summary>
    public void Enable(MacRect caretDipRect)
    {
        if (_disposed)
            return;

        IsEnabled = true;
        _lastCaretRect = caretDipRect;
        CommitSerial = unchecked(CommitSerial + 1u);

        if (PlatformInfo.IsLinux && _textInput != IntPtr.Zero)
        {
            try
            {
                SendEnable();
                SendCursorRectangle(caretDipRect);
                SendCommit();
            }
            catch
            {
            }
        }
    }

    /// <summary>
    /// Disables text input, sending <c>disable</c> (opcode 2) and <c>commit</c> (opcode 7),
    /// clearing any active pre-edit string, and raising an end <see cref="CompositionUpdated"/> event
    /// when a pre-edit composition was active.
    /// </summary>
    public void Disable()
    {
        if (_disposed)
            return;

        bool wasEnabled = IsEnabled;
        IsEnabled = false;
        ResetPendingState();

        if (wasEnabled)
        {
            CommitSerial = unchecked(CommitSerial + 1u);
            if (PlatformInfo.IsLinux && _textInput != IntPtr.Zero)
            {
                try
                {
                    SendDisable();
                    SendCommit();
                }
                catch
                {
                }
            }
        }

        ClearActivePreeditAndEmitEndIfNeeded();
    }

    /// <summary>
    /// Updates the IME candidate window anchor rectangle in surface-local DIP coordinates.
    /// When <see cref="IsEnabled"/> is <see langword="true"/>, sends <c>set_cursor_rectangle</c> (opcode 6)
    /// followed by <c>commit</c> (opcode 7) and increments <see cref="CommitSerial"/>.
    /// </summary>
    public void UpdateCaretRect(MacRect caretDipRect)
    {
        if (_disposed)
            return;

        _lastCaretRect = caretDipRect;
        if (!IsEnabled)
            return;

        CommitSerial = unchecked(CommitSerial + 1u);

        if (PlatformInfo.IsLinux && _textInput != IntPtr.Zero)
        {
            try
            {
                SendCursorRectangle(caretDipRect);
                SendCommit();
            }
            catch
            {
            }
        }
    }

    /// <summary>
    /// Sends the surrounding text context and caret/anchor UTF-16 offsets converted to UTF-8 byte offsets
    /// via <see cref="WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset"/>, issuing
    /// <c>set_surrounding_text</c> (opcode 3) followed by <c>commit</c> (opcode 7) and incrementing <see cref="CommitSerial"/>.
    /// </summary>
    public void UpdateSurroundingText(string text, int cursorUtf16, int anchorUtf16)
    {
        if (_disposed)
            return;

        string wireText = TrimSurroundingTextToWireLimit(
            text ?? string.Empty,
            cursorUtf16,
            anchorUtf16,
            out int adjustedCursorUtf16,
            out int adjustedAnchorUtf16);

        int cursorUtf8 = WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(wireText, adjustedCursorUtf16);
        int anchorUtf8 = WaylandProtocolExtensions.Utf16CharIndexToUtf8ByteOffset(wireText, adjustedAnchorUtf16);

        CommitSerial = unchecked(CommitSerial + 1u);

        if (PlatformInfo.IsLinux && _textInput != IntPtr.Zero)
        {
            try
            {
                SendSurroundingText(wireText, cursorUtf8, anchorUtf8);
                SendCommit();
            }
            catch
            {
            }
        }
    }

    /// <summary>
    /// Simulates a full <c>zwp_text_input_v3</c> double-buffered event batch
    /// (<c>preedit_string</c>, <c>commit_string</c>, and atomic <c>done</c>) for deterministic
    /// headless unit testing on both Windows and Linux without a live Wayland compositor.
    /// </summary>
    public void SimulateProtocolEventsForTest(
        string? preeditUtf8,
        int preeditCursorBeginUtf8,
        int preeditCursorEndUtf8,
        string? commitUtf8,
        uint doneSerial)
    {
        if (_disposed)
            return;

        if (preeditUtf8 != null)
            BufferPreeditString(preeditUtf8, preeditCursorBeginUtf8, preeditCursorEndUtf8);

        if (commitUtf8 != null)
            BufferCommitString(commitUtf8);

        ApplyDone(doneSerial);
    }

    /// <summary>
    /// Simulates a <c>zwp_text_input_v3::delete_surrounding_text</c> event followed by an atomic
    /// <c>done</c> commit for deterministic headless unit testing on Windows and Linux.
    /// </summary>
    public void SimulateDeleteSurroundingTextForTest(int beforeLengthUtf8, int afterLengthUtf8, uint doneSerial)
    {
        if (_disposed)
            return;

        BufferDeleteSurroundingText(Math.Max(0, beforeLengthUtf8), Math.Max(0, afterLengthUtf8));
        ApplyDone(doneSerial);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        IsEnabled = false;
        IsSurfaceEntered = false;
        ActivePreeditText = string.Empty;
        ActivePreeditCursorBegin = 0;
        ActivePreeditCursorEnd = 0;
        _hasActivePreedit = false;
        ResetPendingState();

        // 1. Destroy zwp_text_input_v3 proxy before its manager and before releasing callback handles.
        DestroyTextInputProxyOnly();

        // 2. Destroy zwp_text_input_manager_v3 proxy (opcode 0 + wl_proxy_destroy).
        if (_textInputManager != IntPtr.Zero)
        {
            IntPtr manager = _textInputManager;
            _textInputManager = IntPtr.Zero;
            if (PlatformInfo.IsLinux)
                DestroyProxyWithOpcode(manager, OpcodeManagerDestroy);
        }

        _wlSeat = IntPtr.Zero;
        _targetSurface = IntPtr.Zero;

#if NET8_0_OR_GREATER
        // 3. Release self GCHandle strictly after all proxies referencing it have been destroyed.
        if (_selfHandle.IsAllocated)
        {
            _selfHandle.Free();
            _selfHandle = default;
        }
#endif
    }

    private void TryCreateTextInput()
    {
        if (_disposed || !PlatformInfo.IsLinux || _textInputManager == IntPtr.Zero || _wlSeat == IntPtr.Zero || _textInput != IntPtr.Zero)
            return;

        try
        {
            IntPtr textInputIface = WaylandNative.ProtocolInterfaces.ZwpTextInputV3;
            if (textInputIface == IntPtr.Zero)
                return;

            IntPtr created;
            unsafe
            {
                WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
                args[0].n = 0u;
                args[1].o = _wlSeat;
                created = WaylandNative.wl_proxy_marshal_array_constructor(
                    _textInputManager,
                    OpcodeManagerGetTextInput,
                    args,
                    textInputIface);
            }

            if (created == IntPtr.Zero)
                return;

            _textInput = created;

            if (!TryAttachTextInputListener(created))
            {
                DestroyTextInputProxyOnly();
            }
        }
        catch
        {
            DestroyTextInputProxyOnly();
        }
    }

    private bool TryAttachTextInputListener(IntPtr textInput)
    {
        if (textInput == IntPtr.Zero)
            return false;

#if NET8_0_OR_GREATER
        if (!_selfHandle.IsAllocated)
            _selfHandle = GCHandle.Alloc(this, GCHandleType.Normal);

        return WaylandNative.wl_proxy_add_listener(
            textInput,
            NativeListenerTable.Instance.ZwpTextInputV3,
            GCHandle.ToIntPtr(_selfHandle)) == 0;
#else
        var onEnter = new TextInputEnterDelegate(OnEnterCallback);
        var onLeave = new TextInputLeaveDelegate(OnLeaveCallback);
        var onPreedit = new TextInputPreeditStringDelegate(OnPreeditStringCallback);
        var onCommit = new TextInputCommitStringDelegate(OnCommitStringCallback);
        var onDelete = new TextInputDeleteSurroundingTextDelegate(OnDeleteSurroundingTextCallback);
        var onDone = new TextInputDoneDelegate(OnDoneCallback);

        GCHandle[] handles = new GCHandle[ListenerEntryCount];
        IntPtr table = IntPtr.Zero;

        try
        {
            handles[0] = GCHandle.Alloc(onEnter, GCHandleType.Normal);
            handles[1] = GCHandle.Alloc(onLeave, GCHandleType.Normal);
            handles[2] = GCHandle.Alloc(onPreedit, GCHandleType.Normal);
            handles[3] = GCHandle.Alloc(onCommit, GCHandleType.Normal);
            handles[4] = GCHandle.Alloc(onDelete, GCHandleType.Normal);
            handles[5] = GCHandle.Alloc(onDone, GCHandleType.Normal);

            table = Marshal.AllocHGlobal(IntPtr.Size * ListenerEntryCount);
            Marshal.WriteIntPtr(table, 0 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<TextInputEnterDelegate>(onEnter));
            Marshal.WriteIntPtr(table, 1 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<TextInputLeaveDelegate>(onLeave));
            Marshal.WriteIntPtr(table, 2 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<TextInputPreeditStringDelegate>(onPreedit));
            Marshal.WriteIntPtr(table, 3 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<TextInputCommitStringDelegate>(onCommit));
            Marshal.WriteIntPtr(table, 4 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<TextInputDeleteSurroundingTextDelegate>(onDelete));
            Marshal.WriteIntPtr(table, 5 * IntPtr.Size, Marshal.GetFunctionPointerForDelegate<TextInputDoneDelegate>(onDone));

            if (WaylandNative.wl_proxy_add_listener(textInput, table, IntPtr.Zero) != 0)
            {
                Marshal.FreeHGlobal(table);
                FreeDelegateHandles(handles);
                return false;
            }

            _pinnedDelegateHandles = handles;
            _textInputListenerTable = table;
            return true;
        }
        catch
        {
            if (table != IntPtr.Zero)
                Marshal.FreeHGlobal(table);
            FreeDelegateHandles(handles);
            return false;
        }
#endif
    }

    private void DestroyTextInputProxyOnly()
    {
        if (_textInput != IntPtr.Zero)
        {
            IntPtr textInput = _textInput;
            _textInput = IntPtr.Zero;
            if (PlatformInfo.IsLinux)
                DestroyProxyWithOpcode(textInput, OpcodeTextInputDestroy);
        }

#if !NET8_0_OR_GREATER
        if (_textInputListenerTable != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_textInputListenerTable);
            _textInputListenerTable = IntPtr.Zero;
        }

        if (_pinnedDelegateHandles != null)
        {
            FreeDelegateHandles(_pinnedDelegateHandles);
            _pinnedDelegateHandles = null;
        }
#endif
    }

    private unsafe void SendEnable()
    {
        if (_textInput == IntPtr.Zero)
            return;

        WaylandNative.wl_proxy_marshal_array(_textInput, OpcodeTextInputEnable, null);
    }

    private unsafe void SendDisable()
    {
        if (_textInput == IntPtr.Zero)
            return;

        WaylandNative.wl_proxy_marshal_array(_textInput, OpcodeTextInputDisable, null);
    }

    private unsafe void SendSurroundingText(string text, int cursorUtf8, int anchorUtf8)
    {
        if (_textInput == IntPtr.Zero)
            return;

        IntPtr utf8Ptr = WaylandNative.AllocUtf8String(text);
        try
        {
            WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[3];
            args[0].s = utf8Ptr;
            args[1].i = cursorUtf8;
            args[2].i = anchorUtf8;
            WaylandNative.wl_proxy_marshal_array(_textInput, OpcodeTextInputSetSurroundingText, args);
        }
        finally
        {
            Marshal.FreeHGlobal(utf8Ptr);
        }
    }

    private unsafe void SendCursorRectangle(MacRect caretDipRect)
    {
        if (_textInput == IntPtr.Zero)
            return;

        int x = SanitizeRectCoord(caretDipRect.X);
        int y = SanitizeRectCoord(caretDipRect.Y);
        int width = Math.Max(1, SanitizeRectSize(caretDipRect.Width));
        int height = Math.Max(1, SanitizeRectSize(caretDipRect.Height));

        WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[4];
        args[0].i = x;
        args[1].i = y;
        args[2].i = width;
        args[3].i = height;
        WaylandNative.wl_proxy_marshal_array(_textInput, OpcodeTextInputSetCursorRectangle, args);
    }

    private unsafe void SendCommit()
    {
        if (_textInput == IntPtr.Zero)
            return;

        WaylandNative.wl_proxy_marshal_array(_textInput, OpcodeTextInputCommit, null);
    }

    private static unsafe void DestroyProxyWithOpcode(IntPtr proxy, uint destroyOpcode)
    {
        if (proxy == IntPtr.Zero)
            return;

        try
        {
            WaylandNative.wl_proxy_marshal_array(proxy, destroyOpcode, null);
        }
        catch
        {
        }

        try
        {
            WaylandNative.wl_proxy_destroy(proxy);
        }
        catch
        {
        }
    }

    // -------------------------------------------------------------------------
    // Double-Buffered zwp_text_input_v3 Event Handlers
    // -------------------------------------------------------------------------

    private void OnEnter(IntPtr textInput, IntPtr surface)
    {
        try
        {
            if (_disposed || textInput == IntPtr.Zero || textInput != _textInput)
                return;

            if (_targetSurface != IntPtr.Zero && surface != IntPtr.Zero && surface != _targetSurface)
                return;

            IsSurfaceEntered = true;
            ResetPendingState();

            if (IsEnabled)
            {
                CommitSerial = unchecked(CommitSerial + 1u);
                SendEnable();
                SendCursorRectangle(_lastCaretRect);
                SendCommit();
            }
        }
        catch
        {
        }
    }

    private void OnLeave(IntPtr textInput, IntPtr surface)
    {
        try
        {
            if (_disposed || textInput == IntPtr.Zero || textInput != _textInput)
                return;

            if (_targetSurface != IntPtr.Zero && surface != IntPtr.Zero && surface != _targetSurface)
                return;

            IsSurfaceEntered = false;
            ResetPendingState();
            ClearActivePreeditAndEmitEndIfNeeded();
        }
        catch
        {
        }
    }

    private void OnPreeditString(IntPtr textInput, IntPtr textPtr, int cursorBeginUtf8, int cursorEndUtf8)
    {
        try
        {
            if (_disposed || textInput == IntPtr.Zero || textInput != _textInput)
                return;

            string decoded = textPtr == IntPtr.Zero ? string.Empty : DecodeUtf8(textPtr);
            BufferPreeditString(decoded, cursorBeginUtf8, cursorEndUtf8);
        }
        catch
        {
        }
    }

    private void OnCommitString(IntPtr textInput, IntPtr textPtr)
    {
        try
        {
            if (_disposed || textInput == IntPtr.Zero || textInput != _textInput)
                return;

            string decoded = textPtr == IntPtr.Zero ? string.Empty : DecodeUtf8(textPtr);
            BufferCommitString(decoded);
        }
        catch
        {
        }
    }

    private void OnDeleteSurroundingText(IntPtr textInput, uint beforeLengthUtf8, uint afterLengthUtf8)
    {
        try
        {
            if (_disposed || textInput == IntPtr.Zero || textInput != _textInput)
                return;

            int before = beforeLengthUtf8 > (uint)int.MaxValue ? int.MaxValue : (int)beforeLengthUtf8;
            int after = afterLengthUtf8 > (uint)int.MaxValue ? int.MaxValue : (int)afterLengthUtf8;
            BufferDeleteSurroundingText(before, after);
        }
        catch
        {
        }
    }

    private void OnDone(IntPtr textInput, uint serial)
    {
        try
        {
            if (_disposed || textInput == IntPtr.Zero || textInput != _textInput)
                return;

            ApplyDone(serial);
        }
        catch
        {
        }
    }

    private void BufferPreeditString(string text, int cursorBeginUtf8, int cursorEndUtf8)
    {
        _hasPendingPreedit = true;
        _pendingPreeditText = text ?? string.Empty;
        _pendingPreeditCursorBeginUtf8 = cursorBeginUtf8;
        _pendingPreeditCursorEndUtf8 = cursorEndUtf8;
    }

    private void BufferCommitString(string text)
    {
        _hasPendingCommit = true;
        _pendingCommitText = text ?? string.Empty;
    }

    private void BufferDeleteSurroundingText(int beforeLengthUtf8, int afterLengthUtf8)
    {
        _hasPendingDeleteSurrounding = true;
        _pendingDeleteBeforeUtf8 = Math.Max(0, beforeLengthUtf8);
        _pendingDeleteAfterUtf8 = Math.Max(0, afterLengthUtf8);
    }

    private void ResetPendingState()
    {
        _hasPendingPreedit = false;
        _pendingPreeditText = null;
        _pendingPreeditCursorBeginUtf8 = 0;
        _pendingPreeditCursorEndUtf8 = 0;
        _hasPendingCommit = false;
        _pendingCommitText = null;
        _hasPendingDeleteSurrounding = false;
        _pendingDeleteBeforeUtf8 = 0;
        _pendingDeleteAfterUtf8 = 0;
    }

    private void ApplyDone(uint serial)
    {
        if (_disposed)
            return;

        bool hadPriorPreedit = _hasActivePreedit || ActivePreeditText.Length > 0;

        string nextPreedit = _hasPendingPreedit ? (_pendingPreeditText ?? string.Empty) : string.Empty;
        int nextCursorBeginUtf8 = _hasPendingPreedit ? _pendingPreeditCursorBeginUtf8 : 0;
        int nextCursorEndUtf8 = _hasPendingPreedit ? _pendingPreeditCursorEndUtf8 : 0;

        string commitText = _hasPendingCommit ? (_pendingCommitText ?? string.Empty) : string.Empty;

        int deleteBeforeUtf8 = _hasPendingDeleteSurrounding ? Math.Max(0, _pendingDeleteBeforeUtf8) : 0;
        int deleteAfterUtf8 = _hasPendingDeleteSurrounding ? Math.Max(0, _pendingDeleteAfterUtf8) : 0;

        // Per zwp_text_input_v3 spec, all double-buffered pending event fields reset to initial defaults on done.
        ResetPendingState();
        LastDoneSerial = serial;

        bool hasDelete = deleteBeforeUtf8 > 0 || deleteAfterUtf8 > 0;
        bool hasCommit = commitText.Length > 0;
        bool hasNextPreedit = nextPreedit.Length > 0;

        // 1. Clear prior preedit before surrounding text deletion or finalized commit (or when preedit ends).
        bool clearedPriorPreedit = false;
        if (hadPriorPreedit && (hasDelete || hasCommit || !hasNextPreedit))
        {
            ActivePreeditText = string.Empty;
            ActivePreeditCursorBegin = 0;
            ActivePreeditCursorEnd = 0;
            _hasActivePreedit = false;
            clearedPriorPreedit = true;
            CompositionUpdated?.Invoke(new MacImeCompositionEventArgs(
                string.Empty,
                cursorIndex: 0,
                isActive: false,
                isCommitted: false));
            if (_disposed)
                return;
        }

        // 2. Emit DeleteSurroundingTextRequested if non-zero.
        if (hasDelete)
        {
            DeleteSurroundingTextRequested?.Invoke(deleteBeforeUtf8, deleteAfterUtf8);
            if (_disposed)
                return;
        }

        // 3. Emit TextCommitted if pending commit string is non-empty.
        if (hasCommit)
        {
            TextCommitted?.Invoke(new MacTextInputEventArgs(commitText));
            if (_disposed)
                return;
        }

        // 4. Emit CompositionUpdated (Start / Update / End) with UTF-16 cursor offsets converted from UTF-8 bytes.
        if (hasNextPreedit)
        {
            int cursorBeginUtf16 = nextCursorBeginUtf8 >= 0
                ? WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(nextPreedit, nextCursorBeginUtf8)
                : 0;
            int cursorEndUtf16 = nextCursorEndUtf8 >= 0
                ? WaylandProtocolExtensions.Utf8ByteOffsetToUtf16CharIndex(nextPreedit, nextCursorEndUtf8)
                : cursorBeginUtf16;
            int caretUtf16 = MathHelper.Clamp(
                nextCursorEndUtf8 >= 0 ? cursorEndUtf16 : cursorBeginUtf16,
                0,
                nextPreedit.Length);

            ActivePreeditText = nextPreedit;
            ActivePreeditCursorBegin = MathHelper.Clamp(cursorBeginUtf16, 0, nextPreedit.Length);
            ActivePreeditCursorEnd = MathHelper.Clamp(cursorEndUtf16, 0, nextPreedit.Length);
            _hasActivePreedit = true;

            CompositionUpdated?.Invoke(new MacImeCompositionEventArgs(
                nextPreedit,
                cursorIndex: caretUtf16,
                isActive: true,
                isCommitted: false));
        }
        else if (!clearedPriorPreedit && (_hasActivePreedit || ActivePreeditText.Length > 0))
        {
            ClearActivePreeditAndEmitEndIfNeeded();
        }
    }

    private void ClearActivePreeditAndEmitEndIfNeeded()
    {
        if (!_hasActivePreedit && ActivePreeditText.Length == 0)
            return;

        ActivePreeditText = string.Empty;
        ActivePreeditCursorBegin = 0;
        ActivePreeditCursorEnd = 0;
        _hasActivePreedit = false;
        CompositionUpdated?.Invoke(new MacImeCompositionEventArgs(
            string.Empty,
            cursorIndex: 0,
            isActive: false,
            isCommitted: false));
    }

    private static string TrimSurroundingTextToWireLimit(
        string text,
        int cursorUtf16,
        int anchorUtf16,
        out int adjustedCursorUtf16,
        out int adjustedAnchorUtf16)
    {
        if (text.Length == 0)
        {
            adjustedCursorUtf16 = 0;
            adjustedAnchorUtf16 = 0;
            return string.Empty;
        }

        int clampedCursor = MathHelper.Clamp(cursorUtf16, 0, text.Length);
        int clampedAnchor = MathHelper.Clamp(anchorUtf16, 0, text.Length);

        if (Encoding.UTF8.GetByteCount(text) <= MaxSurroundingTextUtf8Bytes)
        {
            adjustedCursorUtf16 = clampedCursor;
            adjustedAnchorUtf16 = clampedAnchor;
            return text;
        }

        int start = Math.Max(0, clampedCursor - (SafeSurroundingWindowMaxChars / 2));
        int end = Math.Min(text.Length, start + SafeSurroundingWindowMaxChars);
        if (end - start < SafeSurroundingWindowMaxChars)
            start = Math.Max(0, end - SafeSurroundingWindowMaxChars);

        if (start > 0 && start < text.Length && char.IsLowSurrogate(text[start]))
            start++;
        if (end > start && end < text.Length && char.IsHighSurrogate(text[end - 1]))
            end--;

        string window = text.Substring(start, end - start);
        adjustedCursorUtf16 = SnapOffLowSurrogate(window, MathHelper.Clamp(clampedCursor - start, 0, window.Length));
        adjustedAnchorUtf16 = SnapOffLowSurrogate(window, MathHelper.Clamp(clampedAnchor - start, 0, window.Length));
        return window;
    }

    private static int SnapOffLowSurrogate(string text, int index)
    {
        if (index > 0 && index < text.Length && char.IsHighSurrogate(text[index - 1]) && char.IsLowSurrogate(text[index]))
            return index - 1;

        return index;
    }

    private static int SanitizeRectCoord(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
            return 0;

        double rounded = Math.Round(value);
        if (rounded < -32768.0)
            return -32768;
        if (rounded > 32768.0)
            return 32768;
        return (int)rounded;
    }

    private static int SanitizeRectSize(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value) || value <= 0f)
            return 1;

        double rounded = Math.Round(value);
        if (rounded < 1.0)
            return 1;
        if (rounded > 32768.0)
            return 32768;
        return (int)rounded;
    }

    private static string DecodeUtf8(IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return string.Empty;

#if NET8_0_OR_GREATER
        return Marshal.PtrToStringUTF8(ptr) ?? string.Empty;
#else
        return WaylandNative.PtrToStringUtf8(ptr);
#endif
    }

#if NET8_0_OR_GREATER
    private static WaylandTextInputManager? TryGetManager(IntPtr data)
    {
        if (data == IntPtr.Zero)
            return null;

        GCHandle handle = GCHandle.FromIntPtr(data);
        return handle.IsAllocated ? handle.Target as WaylandTextInputManager : null;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnEnter(IntPtr data, IntPtr textInput, IntPtr surface)
    {
        try { TryGetManager(data)?.OnEnter(textInput, surface); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnLeave(IntPtr data, IntPtr textInput, IntPtr surface)
    {
        try { TryGetManager(data)?.OnLeave(textInput, surface); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnPreeditString(IntPtr data, IntPtr textInput, IntPtr textPtr, int cursorBegin, int cursorEnd)
    {
        try { TryGetManager(data)?.OnPreeditString(textInput, textPtr, cursorBegin, cursorEnd); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnCommitString(IntPtr data, IntPtr textInput, IntPtr textPtr)
    {
        try { TryGetManager(data)?.OnCommitString(textInput, textPtr); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDeleteSurroundingText(IntPtr data, IntPtr textInput, uint beforeLength, uint afterLength)
    {
        try { TryGetManager(data)?.OnDeleteSurroundingText(textInput, beforeLength, afterLength); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDone(IntPtr data, IntPtr textInput, uint serial)
    {
        try { TryGetManager(data)?.OnDone(textInput, serial); } catch { }
    }

    private sealed class NativeListenerTable
    {
        private static readonly object s_lock = new();
        private static NativeListenerTable? s_instance;

        public readonly IntPtr ZwpTextInputV3;

        public static NativeListenerTable Instance
        {
            get
            {
                NativeListenerTable? current = s_instance;
                if (current != null)
                    return current;

                lock (s_lock)
                {
                    s_instance ??= new NativeListenerTable();
                    return s_instance;
                }
            }
        }

        private unsafe NativeListenerTable()
        {
            ZwpTextInputV3 = Marshal.AllocHGlobal(IntPtr.Size * ListenerEntryCount);
            Marshal.WriteIntPtr(ZwpTextInputV3, 0 * IntPtr.Size, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnEnter);
            Marshal.WriteIntPtr(ZwpTextInputV3, 1 * IntPtr.Size, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnLeave);
            Marshal.WriteIntPtr(ZwpTextInputV3, 2 * IntPtr.Size, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int, int, void>)&NativeOnPreeditString);
            Marshal.WriteIntPtr(ZwpTextInputV3, 3 * IntPtr.Size, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnCommitString);
            Marshal.WriteIntPtr(ZwpTextInputV3, 4 * IntPtr.Size, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, uint, void>)&NativeOnDeleteSurroundingText);
            Marshal.WriteIntPtr(ZwpTextInputV3, 5 * IntPtr.Size, (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnDone);
        }
    }
#else
    private void OnEnterCallback(IntPtr data, IntPtr textInput, IntPtr surface)
    {
        OnEnter(textInput, surface);
    }

    private void OnLeaveCallback(IntPtr data, IntPtr textInput, IntPtr surface)
    {
        OnLeave(textInput, surface);
    }

    private void OnPreeditStringCallback(IntPtr data, IntPtr textInput, IntPtr textPtr, int cursorBegin, int cursorEnd)
    {
        OnPreeditString(textInput, textPtr, cursorBegin, cursorEnd);
    }

    private void OnCommitStringCallback(IntPtr data, IntPtr textInput, IntPtr textPtr)
    {
        OnCommitString(textInput, textPtr);
    }

    private void OnDeleteSurroundingTextCallback(IntPtr data, IntPtr textInput, uint beforeLength, uint afterLength)
    {
        OnDeleteSurroundingText(textInput, beforeLength, afterLength);
    }

    private void OnDoneCallback(IntPtr data, IntPtr textInput, uint serial)
    {
        OnDone(textInput, serial);
    }

    private static void FreeDelegateHandles(GCHandle[] handles)
    {
        for (int i = 0; i < handles.Length; i++)
        {
            if (handles[i].IsAllocated)
            {
                handles[i].Free();
                handles[i] = default;
            }
        }
    }
#endif
}
