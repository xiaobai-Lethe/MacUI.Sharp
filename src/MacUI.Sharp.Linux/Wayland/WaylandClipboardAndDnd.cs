using System.Diagnostics;
using System.IO;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux Wayland <c>wl_data_device_manager</c> clipboard and Drag-and-Drop controller
/// implementing <see cref="IMacClipboard"/> with zero-deadlock self-owned selection serving,
/// bounded non-blocking POSIX pipe transfers for external clipboard pastes, and incoming OS
/// <c>text/uri-list</c> file drop handling.
/// Gracefully operates as an in-memory clipboard when disconnected or running on non-Linux hosts.
/// </summary>
public sealed class WaylandClipboardAndDnd : IMacClipboard, IDisposable
{
    private const string LibC = "libc";
    private const uint MaxDataDeviceManagerVersion = 3u;

    // wl_data_device_manager::dnd_action bitmask (protocol v3)
    private const uint DndActionNone = 0u;
    private const uint DndActionCopy = 1u;
    private const uint DndActionMove = 2u;

    // Supported clipboard and D&D MIME types
    private const string MimeTextPlainUtf8 = "text/plain;charset=utf-8";
    private const string MimeTextPlainUtf8Spaced = "text/plain; charset=utf-8";
    private const string MimeUtf8String = "UTF8_STRING";
    private const string MimeTextPlain = "text/plain";
    private const string MimeUriList = "text/uri-list";

    // Bounded pipe transfer limits to prevent UI thread stalls or unbounded allocations
    private const int ReceiveTimeoutMs = 500;
    private const int SendTimeoutMs = 500;
    private const int MaxReceiveBytes = 8 * 1024 * 1024; // 8 MiB
    private const int MaxPendingOffers = 32;

    // Linux POSIX fcntl / poll / errno constants
    private const int F_GETFD = 1;
    private const int F_SETFD = 2;
    private const int F_GETFL = 3;
    private const int F_SETFL = 4;
    private const int FD_CLOEXEC = 1;
    private const int O_NONBLOCK = 0x0800;
    private const short POLLOUT = 0x0004;
    private const int EINTR = 4;
    private const int EAGAIN = 11;

    [DllImport(LibC, EntryPoint = "pipe", SetLastError = true)]
    private static unsafe extern int PipeNative(int* fds);

    [DllImport(LibC, EntryPoint = "fcntl", SetLastError = true)]
    private static extern int FcntlNative(int fd, int cmd, int arg);

    [DllImport(LibC, EntryPoint = "poll", SetLastError = true)]
    private static unsafe extern int PollNative(X11Native.PollFd* fds, UIntPtr nfds, int timeout);

    [DllImport(LibC, EntryPoint = "read", SetLastError = true)]
    private static unsafe extern IntPtr ReadNative(int fd, byte* buf, UIntPtr count);

    [DllImport(LibC, EntryPoint = "write", SetLastError = true)]
    private static unsafe extern IntPtr WriteNative(int fd, byte* buf, UIntPtr count);

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataDeviceDataOfferDelegate(IntPtr data, IntPtr device, IntPtr offer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataDeviceEnterDelegate(
        IntPtr data,
        IntPtr device,
        uint serial,
        IntPtr surface,
        int xFixed,
        int yFixed,
        IntPtr offer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataDeviceLeaveDelegate(IntPtr data, IntPtr device);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataDeviceMotionDelegate(IntPtr data, IntPtr device, uint time, int xFixed, int yFixed);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataDeviceDropDelegate(IntPtr data, IntPtr device);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataDeviceSelectionDelegate(IntPtr data, IntPtr device, IntPtr offer);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataSourceTargetDelegate(IntPtr data, IntPtr source, IntPtr mimeTypePtr);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataSourceSendDelegate(IntPtr data, IntPtr source, IntPtr mimeTypePtr, int fd);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataSourceCancelledDelegate(IntPtr data, IntPtr source);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataSourceDndDropPerformedDelegate(IntPtr data, IntPtr source);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataSourceDndFinishedDelegate(IntPtr data, IntPtr source);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataSourceActionDelegate(IntPtr data, IntPtr source, uint dndAction);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataOfferMimeDelegate(IntPtr data, IntPtr offer, IntPtr mimeTypePtr);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataOfferSourceActionsDelegate(IntPtr data, IntPtr offer, uint sourceActions);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void DataOfferActionDelegate(IntPtr data, IntPtr offer, uint dndAction);
#endif

    private sealed class DataOfferState
    {
        private const int MaxMimeTypes = 256;
        private readonly List<string> _mimeTypes = new(8);

        public DataOfferState(IntPtr proxy)
        {
            Proxy = proxy;
        }

        public IntPtr Proxy { get; }
        public string? UriListMime { get; private set; }
        public bool HasUriList => UriListMime != null;
        public uint SourceActions { get; set; }
        public uint NegotiatedAction { get; set; }
        public bool HasActionEvent { get; set; }
        public IReadOnlyList<string> MimeTypes => _mimeTypes;

        public void AddMime(string mime)
        {
            if (string.IsNullOrEmpty(mime) || _mimeTypes.Count >= MaxMimeTypes)
                return;

            for (int i = 0; i < _mimeTypes.Count; i++)
            {
                if (string.Equals(_mimeTypes[i], mime, StringComparison.Ordinal))
                    return;
            }

            _mimeTypes.Add(mime);

            if (UriListMime == null && string.Equals(mime, MimeUriList, StringComparison.OrdinalIgnoreCase))
                UriListMime = mime;
        }
    }

    private readonly object _sync = new();
    private readonly Dictionary<IntPtr, DataOfferState> _pendingOffers = new();

    private IntPtr _wlDisplay;
    private IntPtr _wlSeat;
    private Func<uint>? _serialProvider;
    private IntPtr _dataDeviceManager;
    private uint _dataDeviceManagerVersion;
    private IntPtr _dataDevice;

    // Clipboard selection state
    private IntPtr _ownedDataSource;
    private string? _ownedText;
    private bool _ownsSelection;
    private IntPtr _selectionOffer;
    private DataOfferState? _selectionOfferState;

    // Drag-and-Drop offer state
    private IntPtr _dndOffer;
    private DataOfferState? _dndOfferState;
    private MacPoint _dndPosition;
    private uint _dndEnterSerial;
    private bool _dndAccepted;

    private bool _disposed;

#if NET8_0_OR_GREATER
    private GCHandle _selfHandle;
#else
    private readonly List<Delegate> _pinnedDelegates = new(15);
    private IntPtr _dataDeviceListenerTable;
    private IntPtr _dataSourceListenerTable;
    private IntPtr _dataOfferListenerTable;
#endif

    /// <summary>
    /// Raised when an external OS file drag-and-drop operation drops one or more decoded local file paths
    /// onto the window surface.
    /// </summary>
    public event Action<MacPoint, IReadOnlyList<string>>? FilesDropped;

    /// <summary>
    /// Gets a value indicating whether the Wayland <c>wl_data_device</c> protocol object is actively bound.
    /// </summary>
    public bool IsProtocolConnected
    {
        get
        {
            lock (_sync)
                return !_disposed && _dataDevice != IntPtr.Zero;
        }
    }

    /// <summary>
    /// Binds the compositor's <c>wl_data_device_manager</c> global advertised through <c>wl_registry::global</c>.
    /// If <see cref="AttachSeat"/> has already been invoked, immediately creates the <c>wl_data_device</c>
    /// and attaches its listener table.
    /// </summary>
    public void BindDataDeviceManager(IntPtr registry, uint globalName, uint version)
    {
        if (!PlatformInfo.IsLinux || registry == IntPtr.Zero)
            return;

        lock (_sync)
        {
            if (_disposed || _dataDeviceManager != IntPtr.Zero)
                return;

            try
            {
                uint bindVersion = Math.Min(Math.Max(1u, version), MaxDataDeviceManagerVersion);
                IntPtr manager = WaylandNative.RegistryBind(
                    registry,
                    globalName,
                    WaylandNative.ProtocolInterfaces.WlDataDeviceManager,
                    bindVersion);

                if (manager == IntPtr.Zero)
                    return;

                _dataDeviceManager = manager;
                _dataDeviceManagerVersion = bindVersion;

                TryEnsureDataDeviceLocked();
                TryFlushDisplayLocked();
            }
            catch
            {
                // Keep global binding resilient against partial or mock compositor setups.
            }
        }
    }

    /// <summary>
    /// Associates this controller with a Wayland display, seat, and input-event serial provider.
    /// If <see cref="BindDataDeviceManager"/> has already bound <c>wl_data_device_manager</c>,
    /// immediately obtains the <c>wl_data_device</c> and registers its listener.
    /// </summary>
    public void AttachSeat(IntPtr wlDisplay, IntPtr wlSeat, Func<uint> serialProvider)
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            _wlDisplay = wlDisplay;
            _wlSeat = wlSeat;
            _serialProvider = serialProvider;

            if (!PlatformInfo.IsLinux || _wlDisplay == IntPtr.Zero || _wlSeat == IntPtr.Zero)
                return;

            try
            {
                TryEnsureDataDeviceLocked();
                TryFlushDisplayLocked();
            }
            catch
            {
                // Non-fatal: fallback in-memory clipboard remains operational.
            }
        }
    }

    /// <inheritdoc />
    public string? GetText()
    {
        int readFd;
        lock (_sync)
        {
            if (_disposed)
                return null;

            // Zero-deadlock fast path: serve self-owned selection or offline/disconnected storage directly.
            if (_ownsSelection || _selectionOffer == IntPtr.Zero)
                return _ownedText;

            if (!PlatformInfo.IsLinux || _wlDisplay == IntPtr.Zero || _selectionOfferState == null)
                return _ownedText;

            string? preferredMime = SelectPreferredTextMime(_selectionOfferState);
            if (preferredMime == null)
                return null;

            if (!TryBeginOfferReceiveLocked(_selectionOffer, preferredMime, out readFd))
                return null;
        }

        // Perform bounded poll + pipe read outside _sync so other threads are never blocked on I/O.
        return ReadPipeToUtf8Bounded(readFd, ReceiveTimeoutMs, MaxReceiveBytes);
    }

    /// <inheritdoc />
    public void SetText(string? text)
    {
        string safeText = text ?? string.Empty;

        lock (_sync)
        {
            if (_disposed)
                return;

            _ownedText = safeText;
            _ownsSelection = true;

            if (!PlatformInfo.IsLinux || _dataDevice == IntPtr.Zero || _dataDeviceManager == IntPtr.Zero)
                return;

            IntPtr newSource = IntPtr.Zero;
            try
            {
                newSource = DataDeviceManagerCreateDataSource(_dataDeviceManager);
                if (newSource == IntPtr.Zero)
                    return;

                AttachDataSourceListenerLocked(newSource);
                DataSourceOffer(newSource, MimeTextPlainUtf8);
                DataSourceOffer(newSource, MimeUtf8String);
                DataSourceOffer(newSource, MimeTextPlain);

                uint serial = InvokeSerialProviderSafe(_serialProvider);
                DataDeviceSetSelection(_dataDevice, newSource, serial);

                IntPtr previousSource = _ownedDataSource;
                _ownedDataSource = newSource;

                if (previousSource != IntPtr.Zero && previousSource != newSource)
                    SafeDestroyDataSourceProxy(previousSource);

                TryFlushDisplayLocked();
            }
            catch
            {
                if (newSource != IntPtr.Zero && _ownedDataSource != newSource)
                    SafeDestroyDataSourceProxy(newSource);
            }
        }
    }

    /// <inheritdoc />
    public bool ContainsText()
    {
        lock (_sync)
        {
            if (_disposed)
                return false;

            if (_ownsSelection)
                return !string.IsNullOrEmpty(_ownedText);

            if (_selectionOfferState != null && _selectionOffer != IntPtr.Zero)
                return SelectPreferredTextMime(_selectionOfferState) != null;

            return !string.IsNullOrEmpty(_ownedText);
        }
    }

    /// <inheritdoc />
    public void Clear()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            _ownedText = null;
            _ownsSelection = false;

            if (_selectionOfferState != null)
            {
                SafeDestroyOfferProxy(_selectionOfferState.Proxy);
                _selectionOfferState = null;
            }
            _selectionOffer = IntPtr.Zero;

            if (_ownedDataSource != IntPtr.Zero)
            {
                SafeDestroyDataSourceProxy(_ownedDataSource);
                _ownedDataSource = IntPtr.Zero;
            }

            if (PlatformInfo.IsLinux && _dataDevice != IntPtr.Zero)
            {
                try
                {
                    uint serial = InvokeSerialProviderSafe(_serialProvider);
                    DataDeviceSetSelection(_dataDevice, IntPtr.Zero, serial);
                    TryFlushDisplayLocked();
                }
                catch
                {
                }
            }
        }
    }

    /// <summary>
    /// Simulates an incoming Wayland <c>text/uri-list</c> drop payload so headless unit tests on Windows
    /// and Linux can deterministically verify URI-list parsing and <see cref="FilesDropped"/> delivery.
    /// </summary>
    public void SimulateFilesDroppedForTest(MacPoint position, string? uriListPayload)
    {
        if (_disposed)
            return;

        IReadOnlyList<string> paths = WaylandProtocolExtensions.ParseUriListToLocalPaths(uriListPayload);

        lock (_sync)
        {
            if (_disposed)
                return;

            _dndPosition = position;
        }

        if (paths.Count > 0)
            FilesDropped?.Invoke(position, paths);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            _disposed = true;
            _ownsSelection = false;
            _ownedText = null;
            _dndAccepted = false;

            // 1. Destroy all active and pending wl_data_offer proxies first.
            if (_selectionOfferState != null)
            {
                SafeDestroyOfferProxy(_selectionOfferState.Proxy);
                _selectionOfferState = null;
            }
            _selectionOffer = IntPtr.Zero;

            if (_dndOfferState != null)
            {
                SafeDestroyOfferProxy(_dndOfferState.Proxy);
                _dndOfferState = null;
            }
            _dndOffer = IntPtr.Zero;

            if (_pendingOffers.Count > 0)
            {
                foreach (KeyValuePair<IntPtr, DataOfferState> kv in _pendingOffers)
                    SafeDestroyOfferProxy(kv.Value.Proxy);
                _pendingOffers.Clear();
            }

            // 2. Destroy owned wl_data_source proxy.
            if (_ownedDataSource != IntPtr.Zero)
            {
                SafeDestroyDataSourceProxy(_ownedDataSource);
                _ownedDataSource = IntPtr.Zero;
            }

            // 3. Release and destroy wl_data_device proxy.
            if (_dataDevice != IntPtr.Zero)
            {
                try { DataDeviceRelease(_dataDevice, _dataDeviceManagerVersion); } catch { }
                _dataDevice = IntPtr.Zero;
            }

            // 4. Destroy wl_data_device_manager proxy (no protocol destructor request).
            if (_dataDeviceManager != IntPtr.Zero)
            {
                try { WaylandNative.wl_proxy_destroy(_dataDeviceManager); } catch { }
                _dataDeviceManager = IntPtr.Zero;
            }

            TryFlushDisplayLocked();

            _wlDisplay = IntPtr.Zero;
            _wlSeat = IntPtr.Zero;
            _serialProvider = null;

#if NET8_0_OR_GREATER
            // 5. Free self GCHandle ONLY after all Wayland proxies are destroyed.
            if (_selfHandle.IsAllocated)
            {
                _selfHandle.Free();
                _selfHandle = default;
            }
#else
            // 5. Free listener tables and unpin delegates ONLY after all Wayland proxies are destroyed.
            FreeListenerTable(ref _dataDeviceListenerTable);
            FreeListenerTable(ref _dataSourceListenerTable);
            FreeListenerTable(ref _dataOfferListenerTable);
            _pinnedDelegates.Clear();
#endif
        }
    }

    // -------------------------------------------------------------------------
    // Wayland Protocol Initialization & Event Handlers
    // -------------------------------------------------------------------------

    private void TryEnsureDataDeviceLocked()
    {
        if (_disposed || _dataDevice != IntPtr.Zero || _dataDeviceManager == IntPtr.Zero || _wlSeat == IntPtr.Zero)
            return;

        IntPtr device = DataDeviceManagerGetDataDevice(_dataDeviceManager, _wlSeat);
        if (device == IntPtr.Zero)
            return;

        _dataDevice = device;
        AttachDataDeviceListenerLocked(device);
    }

    private void OnDataDeviceDataOffer(IntPtr data, IntPtr device, IntPtr offer)
    {
        lock (_sync)
        {
            if (_disposed || offer == IntPtr.Zero)
                return;

            try
            {
                if (_pendingOffers.Count >= MaxPendingOffers)
                {
                    SafeDestroyOfferProxy(offer);
                    return;
                }

                var state = new DataOfferState(offer);
                _pendingOffers[offer] = state;
                AttachDataOfferListenerLocked(offer);
            }
            catch
            {
                _pendingOffers.Remove(offer);
                SafeDestroyOfferProxy(offer);
            }
        }
    }

    private void OnDataDeviceEnter(
        IntPtr data,
        IntPtr device,
        uint serial,
        IntPtr surface,
        int xFixed,
        int yFixed,
        IntPtr offer)
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            try
            {
                _dndEnterSerial = serial;
                _dndPosition = new MacPoint(
                    WaylandProtocolExtensions.WlFixedToFloat(xFixed),
                    WaylandProtocolExtensions.WlFixedToFloat(yFixed));

                if (_dndOfferState != null && _dndOfferState.Proxy != offer)
                {
                    SafeDestroyOfferProxy(_dndOfferState.Proxy);
                    _dndOfferState = null;
                    _dndOffer = IntPtr.Zero;
                    _dndAccepted = false;
                }

                if (offer == IntPtr.Zero)
                {
                    _dndOffer = IntPtr.Zero;
                    _dndOfferState = null;
                    _dndAccepted = false;
                    return;
                }

                if (_pendingOffers.TryGetValue(offer, out DataOfferState? pending))
                {
                    _pendingOffers.Remove(offer);
                    _dndOfferState = pending;
                }
                else if (_dndOfferState == null || _dndOfferState.Proxy != offer)
                {
                    _dndOfferState = new DataOfferState(offer);
                }

                _dndOffer = offer;

                if (_dndOfferState.HasUriList)
                {
                    AcceptDndOfferLocked(_dndOfferState, serial);
                }
                else
                {
                    DataOfferAccept(offer, serial, null);
                    DataOfferSetActions(offer, _dataDeviceManagerVersion, DndActionNone, DndActionNone);
                    _dndAccepted = false;
                }

                TryFlushDisplayLocked();
            }
            catch
            {
            }
        }
    }

    private void OnDataDeviceLeave(IntPtr data, IntPtr device)
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            if (_dndOfferState != null)
            {
                SafeDestroyOfferProxy(_dndOfferState.Proxy);
                _dndOfferState = null;
            }

            _dndOffer = IntPtr.Zero;
            _dndAccepted = false;
            TryFlushDisplayLocked();
        }
    }

    private void OnDataDeviceMotion(IntPtr data, IntPtr device, uint time, int xFixed, int yFixed)
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            try
            {
                _dndPosition = new MacPoint(
                    WaylandProtocolExtensions.WlFixedToFloat(xFixed),
                    WaylandProtocolExtensions.WlFixedToFloat(yFixed));

                if (_dndOfferState != null && _dndOffer != IntPtr.Zero && _dndOfferState.HasUriList)
                {
                    AcceptDndOfferLocked(_dndOfferState, _dndEnterSerial);
                    TryFlushDisplayLocked();
                }
            }
            catch
            {
            }
        }
    }

    private void OnDataDeviceDrop(IntPtr data, IntPtr device)
    {
        DataOfferState? offerState;
        bool accepted;
        MacPoint dropPosition;
        uint managerVersion;
        int readFd = -1;
        bool hasReadPipe = false;

        lock (_sync)
        {
            if (_disposed)
                return;

            offerState = _dndOfferState;
            accepted = _dndAccepted;
            dropPosition = _dndPosition;
            managerVersion = _dataDeviceManagerVersion;

            _dndOfferState = null;
            _dndOffer = IntPtr.Zero;
            _dndAccepted = false;

            if (offerState == null || offerState.Proxy == IntPtr.Zero)
                return;

            if (accepted && offerState.UriListMime != null)
            {
                hasReadPipe = TryBeginOfferReceiveLocked(offerState.Proxy, offerState.UriListMime, out readFd);
            }
        }

        IntPtr offerProxy = offerState.Proxy;
        string? uriListPayload = null;
        try
        {
            if (hasReadPipe && readFd >= 0)
            {
                uriListPayload = ReadPipeToUtf8Bounded(readFd, ReceiveTimeoutMs, MaxReceiveBytes);
                readFd = -1;
            }
        }
        finally
        {
            if (readFd >= 0)
                WaylandNative.CloseFd(readFd);

            lock (_sync)
            {
                try
                {
                    bool canFinish =
                        managerVersion >= 3u &&
                        accepted &&
                        offerState.HasUriList &&
                        (!offerState.HasActionEvent || offerState.NegotiatedAction != DndActionNone);

                    if (canFinish)
                        DataOfferFinish(offerProxy, managerVersion);
                }
                catch
                {
                }

                SafeDestroyOfferProxy(offerProxy);
                TryFlushDisplayLocked();
            }
        }

        if (string.IsNullOrEmpty(uriListPayload))
            return;

        IReadOnlyList<string> paths = WaylandProtocolExtensions.ParseUriListToLocalPaths(uriListPayload);
        if (paths.Count > 0)
            FilesDropped?.Invoke(dropPosition, paths);
    }

    private void OnDataDeviceSelection(IntPtr data, IntPtr device, IntPtr offer)
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            try
            {
                if (_selectionOfferState != null && _selectionOfferState.Proxy != offer)
                {
                    SafeDestroyOfferProxy(_selectionOfferState.Proxy);
                    _selectionOfferState = null;
                }

                if (offer == IntPtr.Zero)
                {
                    _selectionOffer = IntPtr.Zero;
                    _selectionOfferState = null;
                    return;
                }

                if (_pendingOffers.TryGetValue(offer, out DataOfferState? pending))
                {
                    _pendingOffers.Remove(offer);
                    _selectionOfferState = pending;
                }
                else if (_selectionOfferState == null || _selectionOfferState.Proxy != offer)
                {
                    _selectionOfferState = new DataOfferState(offer);
                }

                _selectionOffer = offer;
            }
            catch
            {
            }
        }
    }

    private void OnDataSourceTarget(IntPtr data, IntPtr source, IntPtr mimeTypePtr)
    {
        // Informational target MIME notification during drag/selection; no action required for clipboard text.
    }

    private void OnDataSourceSend(IntPtr data, IntPtr source, IntPtr mimeTypePtr, int fd)
    {
        if (fd < 0)
            return;

        byte[]? payloadBytes = null;
        try
        {
            lock (_sync)
            {
                if (!_disposed && source == _ownedDataSource && _ownsSelection && _ownedText != null)
                {
                    payloadBytes = Encoding.UTF8.GetBytes(_ownedText);
                }
            }
        }
        catch
        {
            payloadBytes = null;
        }

        // WriteAllUtf8Bounded ALWAYS closes fd in its finally block.
        WriteAllUtf8Bounded(fd, payloadBytes, SendTimeoutMs);
    }

    private void OnDataSourceCancelled(IntPtr data, IntPtr source)
    {
        lock (_sync)
        {
            if (_disposed || source == IntPtr.Zero)
                return;

            if (source == _ownedDataSource)
            {
                _ownsSelection = false;
                _ownedText = null;
                _ownedDataSource = IntPtr.Zero;
                SafeDestroyDataSourceProxy(source);
                TryFlushDisplayLocked();
            }
        }
    }

    private void OnDataSourceDndDropPerformed(IntPtr data, IntPtr source)
    {
        // Protocol v3 event placeholder for outgoing D&D sources.
    }

    private void OnDataSourceDndFinished(IntPtr data, IntPtr source)
    {
        // Protocol v3 event placeholder for outgoing D&D sources.
    }

    private void OnDataSourceAction(IntPtr data, IntPtr source, uint dndAction)
    {
        // Protocol v3 event placeholder for outgoing D&D sources.
    }

    private void OnDataOfferMime(IntPtr data, IntPtr offer, IntPtr mimeTypePtr)
    {
        lock (_sync)
        {
            if (_disposed || offer == IntPtr.Zero || mimeTypePtr == IntPtr.Zero)
                return;

            try
            {
                string mime = DecodeUtf8(mimeTypePtr);
                if (string.IsNullOrEmpty(mime))
                    return;

                DataOfferState? state = FindOfferStateLocked(offer);
                if (state == null)
                    return;

                state.AddMime(mime);

                // Handle compositors delivering text/uri-list offer events after wl_data_device::enter.
                if (ReferenceEquals(state, _dndOfferState) && !_dndAccepted && state.HasUriList)
                {
                    AcceptDndOfferLocked(state, _dndEnterSerial);
                    TryFlushDisplayLocked();
                }
            }
            catch
            {
            }
        }
    }

    private void OnDataOfferSourceActions(IntPtr data, IntPtr offer, uint sourceActions)
    {
        lock (_sync)
        {
            if (_disposed || offer == IntPtr.Zero)
                return;

            DataOfferState? state = FindOfferStateLocked(offer);
            if (state == null)
                return;

            state.SourceActions = sourceActions;

            if (ReferenceEquals(state, _dndOfferState) && _dndAccepted && state.HasUriList)
            {
                uint preferred = (sourceActions & DndActionCopy) != 0u
                    ? DndActionCopy
                    : ((sourceActions & DndActionMove) != 0u ? DndActionMove : DndActionCopy);
                DataOfferSetActions(offer, _dataDeviceManagerVersion, DndActionCopy | DndActionMove, preferred);
                TryFlushDisplayLocked();
            }
        }
    }

    private void OnDataOfferAction(IntPtr data, IntPtr offer, uint dndAction)
    {
        lock (_sync)
        {
            if (_disposed || offer == IntPtr.Zero)
                return;

            DataOfferState? state = FindOfferStateLocked(offer);
            if (state != null)
            {
                state.NegotiatedAction = dndAction;
                state.HasActionEvent = true;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Internal Helpers (MIME Negotiation, D&D Accept, Bounded Pipe I/O)
    // -------------------------------------------------------------------------

    private void AcceptDndOfferLocked(DataOfferState state, uint serial)
    {
        string mime = state.UriListMime ?? MimeUriList;
        DataOfferAccept(state.Proxy, serial, mime);

        uint preferred = (state.SourceActions == 0u || (state.SourceActions & DndActionCopy) != 0u)
            ? DndActionCopy
            : ((state.SourceActions & DndActionMove) != 0u ? DndActionMove : DndActionCopy);
        DataOfferSetActions(state.Proxy, _dataDeviceManagerVersion, DndActionCopy | DndActionMove, preferred);
        _dndAccepted = true;
    }

    private DataOfferState? FindOfferStateLocked(IntPtr offer)
    {
        if (_pendingOffers.TryGetValue(offer, out DataOfferState? pending))
            return pending;

        if (_dndOfferState != null && _dndOfferState.Proxy == offer)
            return _dndOfferState;

        if (_selectionOfferState != null && _selectionOfferState.Proxy == offer)
            return _selectionOfferState;

        return null;
    }

    private static string? SelectPreferredTextMime(DataOfferState state)
    {
        IReadOnlyList<string> offered = state.MimeTypes;
        if (offered.Count == 0)
            return null;

        string? matchedUtf8Spaced = null;
        string? matchedUtf8String = null;
        string? matchedPlain = null;

        for (int i = 0; i < offered.Count; i++)
        {
            string mime = offered[i];
            if (string.Equals(mime, MimeTextPlainUtf8, StringComparison.OrdinalIgnoreCase))
                return mime;

            if (matchedUtf8String == null && string.Equals(mime, MimeUtf8String, StringComparison.Ordinal))
                matchedUtf8String = mime;
            else if (matchedPlain == null && string.Equals(mime, MimeTextPlain, StringComparison.OrdinalIgnoreCase))
                matchedPlain = mime;
            else if (matchedUtf8Spaced == null && string.Equals(mime, MimeTextPlainUtf8Spaced, StringComparison.OrdinalIgnoreCase))
                matchedUtf8Spaced = mime;
        }

        return matchedUtf8String ?? matchedPlain ?? matchedUtf8Spaced;
    }

    private bool TryBeginOfferReceiveLocked(IntPtr offer, string mimeType, out int readFd)
    {
        readFd = -1;
        if (!PlatformInfo.IsLinux || _wlDisplay == IntPtr.Zero || offer == IntPtr.Zero || string.IsNullOrEmpty(mimeType))
            return false;

        int writeFd = -1;
        try
        {
            unsafe
            {
                int* pipeFds = stackalloc int[2];
                pipeFds[0] = -1;
                pipeFds[1] = -1;
                if (PipeNative(pipeFds) != 0)
                    return false;

                readFd = pipeFds[0];
                writeFd = pipeFds[1];
            }

            ConfigurePipeFdFlags(readFd, closeOnExec: true, nonBlocking: true);
            ConfigurePipeFdFlags(writeFd, closeOnExec: true, nonBlocking: false);

            DataOfferReceive(offer, mimeType, writeFd);
            WaylandNative.CloseFd(writeFd);
            writeFd = -1;

            TryFlushDisplayLocked();
            return true;
        }
        catch
        {
            if (writeFd >= 0)
                WaylandNative.CloseFd(writeFd);
            if (readFd >= 0)
            {
                WaylandNative.CloseFd(readFd);
                readFd = -1;
            }
            return false;
        }
    }

    private static string? ReadPipeToUtf8Bounded(int readFd, int timeoutMs, int maxBytes)
    {
        if (readFd < 0)
            return null;

        try
        {
            var sw = Stopwatch.StartNew();
            using var ms = new MemoryStream(4096);
            byte[] chunk = new byte[16384];
            int totalRead = 0;
            bool sawEof = false;

            while (totalRead < maxBytes)
            {
                int remainingMs = timeoutMs - (int)sw.ElapsedMilliseconds;
                if (remainingMs <= 0)
                    break;

                int pollResult;
                short revents;
                unsafe
                {
                    var pfd = new X11Native.PollFd
                    {
                        fd = readFd,
                        events = X11Native.POLLIN,
                        revents = 0
                    };
                    pollResult = PollNative(&pfd, new UIntPtr(1u), remainingMs);
                    revents = pfd.revents;
                }

                if (pollResult == 0)
                    break;

                if (pollResult < 0)
                {
                    if (Marshal.GetLastWin32Error() == EINTR)
                        continue;
                    break;
                }

                if ((revents & X11Native.POLLIN) != 0)
                {
                    bool finished = false;
                    while (totalRead < maxBytes)
                    {
                        int toRead = Math.Min(chunk.Length, maxBytes - totalRead);
                        long bytesRead;
                        unsafe
                        {
                            fixed (byte* pChunk = chunk)
                            {
                                bytesRead = ReadNative(readFd, pChunk, new UIntPtr((uint)toRead)).ToInt64();
                            }
                        }

                        if (bytesRead > 0)
                        {
                            int count = (int)bytesRead;
                            ms.Write(chunk, 0, count);
                            totalRead += count;
                        }
                        else if (bytesRead == 0)
                        {
                            sawEof = true;
                            finished = true;
                            break;
                        }
                        else
                        {
                            int errno = Marshal.GetLastWin32Error();
                            if (errno == EINTR)
                                continue;
                            if (errno == EAGAIN)
                                break;
                            finished = true;
                            break;
                        }
                    }

                    if (finished)
                        break;
                }
                else if ((revents & (X11Native.POLLHUP | X11Native.POLLERR | X11Native.POLLNVAL)) != 0)
                {
                    if ((revents & X11Native.POLLHUP) != 0)
                        sawEof = true;
                    break;
                }
            }

            if (totalRead == 0 && !sawEof)
                return null;

            if (totalRead == 0)
                return string.Empty;

            return Encoding.UTF8.GetString(ms.GetBuffer(), 0, totalRead);
        }
        catch
        {
            return null;
        }
        finally
        {
            WaylandNative.CloseFd(readFd);
        }
    }

    private static void WriteAllUtf8Bounded(int fd, byte[]? payload, int timeoutMs)
    {
        if (fd < 0)
            return;

        try
        {
            if (payload == null || payload.Length == 0)
                return;

            ConfigurePipeFdFlags(fd, closeOnExec: false, nonBlocking: true);

            var sw = Stopwatch.StartNew();
            int offset = 0;

            while (offset < payload.Length)
            {
                int remainingMs = timeoutMs - (int)sw.ElapsedMilliseconds;
                if (remainingMs <= 0)
                    break;

                int pollResult;
                short revents;
                unsafe
                {
                    var pfd = new X11Native.PollFd
                    {
                        fd = fd,
                        events = POLLOUT,
                        revents = 0
                    };
                    pollResult = PollNative(&pfd, new UIntPtr(1u), remainingMs);
                    revents = pfd.revents;
                }

                if (pollResult == 0)
                    break;

                if (pollResult < 0)
                {
                    if (Marshal.GetLastWin32Error() == EINTR)
                        continue;
                    break;
                }

                if ((revents & (X11Native.POLLERR | X11Native.POLLHUP | X11Native.POLLNVAL)) != 0)
                    break;

                if ((revents & POLLOUT) == 0)
                    continue;

                int toWrite = payload.Length - offset;
                long written;
                unsafe
                {
                    fixed (byte* pPayload = payload)
                    {
                        written = WriteNative(fd, pPayload + offset, new UIntPtr((uint)toWrite)).ToInt64();
                    }
                }

                if (written > 0)
                {
                    offset += (int)written;
                }
                else if (written == 0)
                {
                    break;
                }
                else
                {
                    int errno = Marshal.GetLastWin32Error();
                    if (errno == EINTR || errno == EAGAIN)
                        continue;
                    break;
                }
            }
        }
        catch
        {
            // Ignore broken pipes or closed paste targets.
        }
        finally
        {
            WaylandNative.CloseFd(fd);
        }
    }

    private static void ConfigurePipeFdFlags(int fd, bool closeOnExec, bool nonBlocking)
    {
        if (fd < 0)
            return;

        try
        {
            if (closeOnExec)
            {
                int fdFlags = FcntlNative(fd, F_GETFD, 0);
                if (fdFlags >= 0)
                    FcntlNative(fd, F_SETFD, fdFlags | FD_CLOEXEC);
            }

            if (nonBlocking)
            {
                int statusFlags = FcntlNative(fd, F_GETFL, 0);
                if (statusFlags >= 0)
                    FcntlNative(fd, F_SETFL, statusFlags | O_NONBLOCK);
            }
        }
        catch
        {
        }
    }

    private static uint InvokeSerialProviderSafe(Func<uint>? serialProvider)
    {
        if (serialProvider == null)
            return 0u;

        try
        {
            return serialProvider();
        }
        catch
        {
            return 0u;
        }
    }

    private void TryFlushDisplayLocked()
    {
        if (!PlatformInfo.IsLinux || _wlDisplay == IntPtr.Zero)
            return;

        try
        {
            WaylandNative.wl_display_flush(_wlDisplay);
        }
        catch
        {
        }
    }

    private static void SafeDestroyDataSourceProxy(IntPtr source)
    {
        if (source == IntPtr.Zero)
            return;

        try { DataSourceDestroy(source); } catch { }
    }

    private static void SafeDestroyOfferProxy(IntPtr offer)
    {
        if (offer == IntPtr.Zero)
            return;

        try { DataOfferDestroy(offer); } catch { }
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

    // -------------------------------------------------------------------------
    // Non-Variadic Wayland Protocol Marshaling (wl_data_device_manager v1-v3)
    // -------------------------------------------------------------------------

    private static unsafe IntPtr DataDeviceManagerCreateDataSource(IntPtr manager)
    {
        if (manager == IntPtr.Zero)
            return IntPtr.Zero;

        WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[1];
        args[0].n = 0u;
        return WaylandNative.wl_proxy_marshal_array_constructor(
            manager,
            0u,
            args,
            WaylandNative.ProtocolInterfaces.WlDataSource);
    }

    private static unsafe IntPtr DataDeviceManagerGetDataDevice(IntPtr manager, IntPtr seat)
    {
        if (manager == IntPtr.Zero || seat == IntPtr.Zero)
            return IntPtr.Zero;

        WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
        args[0].n = 0u;
        args[1].o = seat;
        return WaylandNative.wl_proxy_marshal_array_constructor(
            manager,
            1u,
            args,
            WaylandNative.ProtocolInterfaces.WlDataDevice);
    }

    private static unsafe void DataDeviceSetSelection(IntPtr dataDevice, IntPtr source, uint serial)
    {
        if (dataDevice == IntPtr.Zero)
            return;

        WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
        args[0].o = source;
        args[1].u = serial;
        WaylandNative.wl_proxy_marshal_array(dataDevice, 1u, args);
    }

    private static unsafe void DataDeviceRelease(IntPtr dataDevice, uint managerVersion)
    {
        if (dataDevice == IntPtr.Zero)
            return;

        if (managerVersion >= 2u)
            WaylandNative.wl_proxy_marshal_array(dataDevice, 2u, null);
        WaylandNative.wl_proxy_destroy(dataDevice);
    }

    private static unsafe void DataSourceOffer(IntPtr source, string mimeType)
    {
        if (source == IntPtr.Zero || string.IsNullOrEmpty(mimeType))
            return;

        IntPtr utf8 = WaylandNative.AllocUtf8String(mimeType);
        try
        {
            WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[1];
            args[0].s = utf8;
            WaylandNative.wl_proxy_marshal_array(source, 0u, args);
        }
        finally
        {
            Marshal.FreeHGlobal(utf8);
        }
    }

    private static unsafe void DataSourceDestroy(IntPtr source)
    {
        if (source == IntPtr.Zero)
            return;

        WaylandNative.wl_proxy_marshal_array(source, 1u, null);
        WaylandNative.wl_proxy_destroy(source);
    }

    private static unsafe void DataOfferAccept(IntPtr offer, uint serial, string? mimeType)
    {
        if (offer == IntPtr.Zero)
            return;

        IntPtr utf8 = mimeType != null ? WaylandNative.AllocUtf8String(mimeType) : IntPtr.Zero;
        try
        {
            WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
            args[0].u = serial;
            args[1].s = utf8;
            WaylandNative.wl_proxy_marshal_array(offer, 0u, args);
        }
        finally
        {
            if (utf8 != IntPtr.Zero)
                Marshal.FreeHGlobal(utf8);
        }
    }

    private static unsafe void DataOfferReceive(IntPtr offer, string mimeType, int fd)
    {
        if (offer == IntPtr.Zero || string.IsNullOrEmpty(mimeType) || fd < 0)
            return;

        IntPtr utf8 = WaylandNative.AllocUtf8String(mimeType);
        try
        {
            WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
            args[0].s = utf8;
            args[1].h = fd;
            WaylandNative.wl_proxy_marshal_array(offer, 1u, args);
        }
        finally
        {
            Marshal.FreeHGlobal(utf8);
        }
    }

    private static unsafe void DataOfferDestroy(IntPtr offer)
    {
        if (offer == IntPtr.Zero)
            return;

        WaylandNative.wl_proxy_marshal_array(offer, 2u, null);
        WaylandNative.wl_proxy_destroy(offer);
    }

    private static unsafe void DataOfferFinish(IntPtr offer, uint managerVersion)
    {
        if (offer == IntPtr.Zero || managerVersion < 3u)
            return;

        WaylandNative.wl_proxy_marshal_array(offer, 3u, null);
    }

    private static unsafe void DataOfferSetActions(IntPtr offer, uint managerVersion, uint dndActions, uint preferredAction)
    {
        if (offer == IntPtr.Zero || managerVersion < 3u)
            return;

        WaylandNative.wl_argument* args = stackalloc WaylandNative.wl_argument[2];
        args[0].u = dndActions;
        args[1].u = preferredAction;
        WaylandNative.wl_proxy_marshal_array(offer, 4u, args);
    }

    // -------------------------------------------------------------------------
    // Native Listener Registration (UnmanagedCallersOnly on .NET 8+, Pinned Delegates on net48)
    // -------------------------------------------------------------------------

#if NET8_0_OR_GREATER
    private IntPtr GetSelfUserDataLocked()
    {
        if (!_selfHandle.IsAllocated)
            _selfHandle = GCHandle.Alloc(this, GCHandleType.Normal);

        return GCHandle.ToIntPtr(_selfHandle);
    }

    private void AttachDataDeviceListenerLocked(IntPtr dataDevice)
    {
        WaylandNative.wl_proxy_add_listener(dataDevice, NativeListenerTables.Instance.DataDevice, GetSelfUserDataLocked());
    }

    private void AttachDataSourceListenerLocked(IntPtr dataSource)
    {
        WaylandNative.wl_proxy_add_listener(dataSource, NativeListenerTables.Instance.DataSource, GetSelfUserDataLocked());
    }

    private void AttachDataOfferListenerLocked(IntPtr dataOffer)
    {
        WaylandNative.wl_proxy_add_listener(dataOffer, NativeListenerTables.Instance.DataOffer, GetSelfUserDataLocked());
    }

    private static WaylandClipboardAndDnd? TryGetOwnerFromData(IntPtr data)
    {
        if (data == IntPtr.Zero)
            return null;

        GCHandle handle = GCHandle.FromIntPtr(data);
        return handle.IsAllocated ? handle.Target as WaylandClipboardAndDnd : null;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataDeviceDataOffer(IntPtr data, IntPtr device, IntPtr offer)
    {
        try { TryGetOwnerFromData(data)?.OnDataDeviceDataOffer(data, device, offer); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataDeviceEnter(
        IntPtr data,
        IntPtr device,
        uint serial,
        IntPtr surface,
        int xFixed,
        int yFixed,
        IntPtr offer)
    {
        try { TryGetOwnerFromData(data)?.OnDataDeviceEnter(data, device, serial, surface, xFixed, yFixed, offer); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataDeviceLeave(IntPtr data, IntPtr device)
    {
        try { TryGetOwnerFromData(data)?.OnDataDeviceLeave(data, device); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataDeviceMotion(IntPtr data, IntPtr device, uint time, int xFixed, int yFixed)
    {
        try { TryGetOwnerFromData(data)?.OnDataDeviceMotion(data, device, time, xFixed, yFixed); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataDeviceDrop(IntPtr data, IntPtr device)
    {
        try { TryGetOwnerFromData(data)?.OnDataDeviceDrop(data, device); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataDeviceSelection(IntPtr data, IntPtr device, IntPtr offer)
    {
        try { TryGetOwnerFromData(data)?.OnDataDeviceSelection(data, device, offer); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataSourceTarget(IntPtr data, IntPtr source, IntPtr mimeTypePtr)
    {
        try { TryGetOwnerFromData(data)?.OnDataSourceTarget(data, source, mimeTypePtr); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataSourceSend(IntPtr data, IntPtr source, IntPtr mimeTypePtr, int fd)
    {
        bool fdClaimed = false;
        try
        {
            WaylandClipboardAndDnd? owner = TryGetOwnerFromData(data);
            if (owner != null)
            {
                // OnDataSourceSend always owns and closes fd in its finally block.
                fdClaimed = true;
                owner.OnDataSourceSend(data, source, mimeTypePtr, fd);
            }
        }
        catch
        {
        }
        finally
        {
            if (!fdClaimed && fd >= 0)
                WaylandNative.CloseFd(fd);
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataSourceCancelled(IntPtr data, IntPtr source)
    {
        try { TryGetOwnerFromData(data)?.OnDataSourceCancelled(data, source); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataSourceDndDropPerformed(IntPtr data, IntPtr source)
    {
        try { TryGetOwnerFromData(data)?.OnDataSourceDndDropPerformed(data, source); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataSourceDndFinished(IntPtr data, IntPtr source)
    {
        try { TryGetOwnerFromData(data)?.OnDataSourceDndFinished(data, source); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataSourceAction(IntPtr data, IntPtr source, uint dndAction)
    {
        try { TryGetOwnerFromData(data)?.OnDataSourceAction(data, source, dndAction); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataOfferMime(IntPtr data, IntPtr offer, IntPtr mimeTypePtr)
    {
        try { TryGetOwnerFromData(data)?.OnDataOfferMime(data, offer, mimeTypePtr); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataOfferSourceActions(IntPtr data, IntPtr offer, uint sourceActions)
    {
        try { TryGetOwnerFromData(data)?.OnDataOfferSourceActions(data, offer, sourceActions); } catch { }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvCdecl) })]
    private static void NativeOnDataOfferAction(IntPtr data, IntPtr offer, uint dndAction)
    {
        try { TryGetOwnerFromData(data)?.OnDataOfferAction(data, offer, dndAction); } catch { }
    }

    private sealed class NativeListenerTables
    {
        private static readonly object s_lock = new();
        private static NativeListenerTables? s_instance;

        public readonly IntPtr DataDevice;
        public readonly IntPtr DataSource;
        public readonly IntPtr DataOffer;

        public static NativeListenerTables Instance
        {
            get
            {
                NativeListenerTables? current = s_instance;
                if (current != null)
                    return current;

                lock (s_lock)
                {
                    s_instance ??= new NativeListenerTables();
                    return s_instance;
                }
            }
        }

        private unsafe NativeListenerTables()
        {
            DataDevice = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnDataDeviceDataOffer,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, IntPtr, int, int, IntPtr, void>)&NativeOnDataDeviceEnter,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnDataDeviceLeave,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, int, int, void>)&NativeOnDataDeviceMotion,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnDataDeviceDrop,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnDataDeviceSelection);

            DataSource = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnDataSourceTarget,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int, void>)&NativeOnDataSourceSend,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnDataSourceCancelled,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnDataSourceDndDropPerformed,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, void>)&NativeOnDataSourceDndFinished,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnDataSourceAction);

            DataOffer = AllocTable(
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, void>)&NativeOnDataOfferMime,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnDataOfferSourceActions,
                (IntPtr)(delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, void>)&NativeOnDataOfferAction);
        }

        private static IntPtr AllocTable(params IntPtr[] entries)
        {
            IntPtr table = Marshal.AllocHGlobal(IntPtr.Size * entries.Length);
            for (int i = 0; i < entries.Length; i++)
                Marshal.WriteIntPtr(table, i * IntPtr.Size, entries[i]);
            return table;
        }
    }
#else
    private IntPtr PinCallback<TDelegate>(TDelegate callback) where TDelegate : Delegate
    {
        _pinnedDelegates.Add(callback);
        return Marshal.GetFunctionPointerForDelegate<TDelegate>(callback);
    }

    private static IntPtr AllocTable(params IntPtr[] entries)
    {
        IntPtr table = Marshal.AllocHGlobal(IntPtr.Size * entries.Length);
        for (int i = 0; i < entries.Length; i++)
            Marshal.WriteIntPtr(table, i * IntPtr.Size, entries[i]);
        return table;
    }

    private static void FreeListenerTable(ref IntPtr table)
    {
        if (table != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(table);
            table = IntPtr.Zero;
        }
    }

    private void AttachDataDeviceListenerLocked(IntPtr dataDevice)
    {
        if (_dataDeviceListenerTable == IntPtr.Zero)
        {
            _dataDeviceListenerTable = AllocTable(
                PinCallback<DataDeviceDataOfferDelegate>(OnDataDeviceDataOffer),
                PinCallback<DataDeviceEnterDelegate>(OnDataDeviceEnter),
                PinCallback<DataDeviceLeaveDelegate>(OnDataDeviceLeave),
                PinCallback<DataDeviceMotionDelegate>(OnDataDeviceMotion),
                PinCallback<DataDeviceDropDelegate>(OnDataDeviceDrop),
                PinCallback<DataDeviceSelectionDelegate>(OnDataDeviceSelection));
        }

        WaylandNative.wl_proxy_add_listener(dataDevice, _dataDeviceListenerTable, IntPtr.Zero);
    }

    private void AttachDataSourceListenerLocked(IntPtr dataSource)
    {
        if (_dataSourceListenerTable == IntPtr.Zero)
        {
            _dataSourceListenerTable = AllocTable(
                PinCallback<DataSourceTargetDelegate>(OnDataSourceTarget),
                PinCallback<DataSourceSendDelegate>(OnDataSourceSend),
                PinCallback<DataSourceCancelledDelegate>(OnDataSourceCancelled),
                PinCallback<DataSourceDndDropPerformedDelegate>(OnDataSourceDndDropPerformed),
                PinCallback<DataSourceDndFinishedDelegate>(OnDataSourceDndFinished),
                PinCallback<DataSourceActionDelegate>(OnDataSourceAction));
        }

        WaylandNative.wl_proxy_add_listener(dataSource, _dataSourceListenerTable, IntPtr.Zero);
    }

    private void AttachDataOfferListenerLocked(IntPtr dataOffer)
    {
        if (_dataOfferListenerTable == IntPtr.Zero)
        {
            _dataOfferListenerTable = AllocTable(
                PinCallback<DataOfferMimeDelegate>(OnDataOfferMime),
                PinCallback<DataOfferSourceActionsDelegate>(OnDataOfferSourceActions),
                PinCallback<DataOfferActionDelegate>(OnDataOfferAction));
        }

        WaylandNative.wl_proxy_add_listener(dataOffer, _dataOfferListenerTable, IntPtr.Zero);
    }
#endif
}
