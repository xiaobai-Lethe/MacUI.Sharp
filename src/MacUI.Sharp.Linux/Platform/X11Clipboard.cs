using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux X11 ICCCM/Freedesktop <c>CLIPBOARD</c> and <c>PRIMARY</c> selection implementation
/// supporting <see cref="IRichClipboard"/> (plain text, HTML <c>text/html</c>, RTF <c>text/rtf</c>,
/// PNG images <c>image/png</c>, and file lists <c>text/uri-list</c> / <c>x-special/gnome-copied-files</c>),
/// ICCCM <c>TIMESTAMP</c>, Freedesktop <c>CLIPBOARD_MANAGER</c> <c>SAVE_TARGETS</c> handoff on close,
/// bidirectional <c>INCR</c> large-payload streaming (inbound &amp; outbound &gt; 256 KB) while preserving
/// unrelated Xdnd/property events via <c>XPutBackEvent</c>, zero-deadlock same-process short-circuiting,
/// and graceful thread-safe in-memory fallback when disconnected (<see cref="IntPtr.Zero"/>) or running on
/// a non-Linux host.
/// </summary>
public sealed class X11Clipboard : IRichClipboard, IDisposable
{
    /// <summary>
    /// Payload size threshold in bytes (256 KB) above which outbound X11 <c>SelectionRequest</c> replies
    /// automatically switch to ICCCM §2.7.2 <c>INCR</c> incremental chunked transfers.
    /// </summary>
    public const int IncrThresholdBytes = 262144;

    private const int MinIncrChunkSize = 1024;
    private const int MaxIncrChunkSize = 1048576;
    private const int OutboundIncrTimeoutMs = 5000;
    private const int MaxActiveOutboundIncrTransfers = 32;
    private const int DefaultClipboardManagerFlushTimeoutMs = 400;
    private const int MaxClipboardManagerFlushTimeoutMs = 5000;
    private const int ExternalSelectionTimeoutMs = 150;
    private const int ExternalSelectionPollDelayMs = 2;
    private const int IncrChunkTimeoutMs = 1000;
    private const int IncrTotalTimeoutMs = 5000;
    private const int MaxTransferBytes = 16 * 1024 * 1024;
    private const int PropertyReadWords = 1024 * 1024; // 4 MiB in 32-bit units
    private const int PropertyNewValue = 0;
    private const int PropertyDelete = 1;
    private const int XA_PRIMARY = 1;
    private const int XA_INTEGER = 19;
    private const string RawPngFormatKey = "x11-clipboard-raw-png";

    private static readonly IntPtr PrimarySelectionAtom = new IntPtr(XA_PRIMARY);
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly object s_processOwnerSync = new();
    private static IntPtr s_processOwnerWindow;
    private static MacDataObject? s_processOwnerData;
    private static IntPtr s_primaryProcessOwnerWindow;
    private static string? s_primaryProcessOwnerText;

    private readonly struct OutboundIncrKey : IEquatable<OutboundIncrKey>
    {
        public readonly IntPtr RequestorWindow;
        public readonly IntPtr PropertyAtom;

        public OutboundIncrKey(IntPtr requestorWindow, IntPtr propertyAtom)
        {
            RequestorWindow = requestorWindow;
            PropertyAtom = propertyAtom;
        }

        public bool Equals(OutboundIncrKey other) =>
            RequestorWindow == other.RequestorWindow && PropertyAtom == other.PropertyAtom;

        public override bool Equals(object? obj) => obj is OutboundIncrKey other && Equals(other);

        public override int GetHashCode()
        {
            unchecked
            {
                return (RequestorWindow.GetHashCode() * 397) ^ PropertyAtom.GetHashCode();
            }
        }
    }

    private sealed class OutboundIncrTransfer
    {
        public OutboundIncrTransfer(
            IntPtr window,
            IntPtr property,
            IntPtr target,
            IReadOnlyList<byte[]> chunks,
            long startedTimestamp)
        {
            Window = window;
            Property = property;
            Target = target;
            Chunks = chunks;
            NextChunkIndex = 0;
            StartedTimestamp = startedTimestamp;
            LastActivityTimestamp = startedTimestamp;
        }

        public IntPtr Window { get; }
        public IntPtr Property { get; }
        public IntPtr Target { get; }
        public IReadOnlyList<byte[]> Chunks { get; }
        public int NextChunkIndex { get; set; }
        public long StartedTimestamp { get; }
        public long LastActivityTimestamp { get; set; }
    }

    [DllImport(X11Native.LibX11, EntryPoint = "XPutBackEvent")]
    private static extern int XPutBackEvent(IntPtr display, ref X11Native.XEvent ev);

    [DllImport(X11Native.LibX11, EntryPoint = "XSelectInput")]
    private static extern int XSelectInput(IntPtr display, IntPtr window, IntPtr eventMask);

    private readonly object _sync = new();
    private readonly IntPtr _display;
    private readonly IntPtr _window;
    private readonly InMemoryClipboard _local = new();
    private readonly Dictionary<OutboundIncrKey, OutboundIncrTransfer> _activeOutboundIncrTransfers = new();
    private readonly Dictionary<IntPtr, IntPtr> _outboundIncrWindowMasks = new();

    private bool _atomsInitialized;
    private IntPtr _clipboardAtom;
    private IntPtr _clipboardManagerAtom;
    private IntPtr _saveTargetsAtom;
    private IntPtr _saveTargetsPropertyAtom;
    private IntPtr _targetsAtom;
    private IntPtr _timestampAtom;
    private IntPtr _utf8StringAtom;
    private IntPtr _textPlainUtf8Atom;
    private IntPtr _textPlainAtom;
    private IntPtr _stringAtom;
    private IntPtr _textAtom;
    private IntPtr _textHtmlAtom;
    private IntPtr _textRtfAtom;
    private IntPtr _applicationRtfAtom;
    private IntPtr _imagePngAtom;
    private IntPtr _textUriListAtom;
    private IntPtr _gnomeCopiedFilesAtom;
    private IntPtr _incrAtom;
    private IntPtr _transferPropertyAtom;
    private byte[]? _cachedPngBytes;
    private string? _localPrimaryText;
    private bool _ownsSelection;
    private bool _ownsPrimarySelection;
    private IntPtr _lastEventTimestamp = new IntPtr(X11Native.CurrentTime);
    private IntPtr _ownershipTimestamp = new IntPtr(X11Native.CurrentTime);
    private IntPtr _primaryOwnershipTimestamp = new IntPtr(X11Native.CurrentTime);
    private bool _disposed;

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

    private bool HasNativeDisplay => PlatformInfo.IsLinux && _display != IntPtr.Zero && _window != IntPtr.Zero;

    /// <summary>
    /// Gets a value indicating whether this clipboard is actively attached to a Linux X11 display and window.
    /// </summary>
    public bool IsConnected => !_disposed && HasNativeDisplay;

    /// <summary>
    /// Gets the X11 server timestamp used when acquiring <c>CLIPBOARD</c> selection ownership
    /// (<see cref="X11Native.CurrentTime"/> until an X11 event timestamp is recorded).
    /// </summary>
    public IntPtr OwnershipTimestamp
    {
        get
        {
            lock (_sync)
                return _ownershipTimestamp;
        }
    }

    /// <summary>
    /// Gets the number of currently active outbound <c>INCR</c> streaming transfers.
    /// </summary>
    public int ActiveOutboundIncrTransferCount
    {
        get
        {
            lock (_sync)
            {
                EvictStaleOutboundIncrTransfersLocked();
                return _activeOutboundIncrTransfers.Count;
            }
        }
    }

    /// <summary>
    /// Records the most recent non-zero X11 event timestamp observed by the owning window so subsequent
    /// selection ownership acquisitions and ICCCM <c>TIMESTAMP</c> replies carry an accurate server time.
    /// </summary>
    public void UpdateEventTimestamp(IntPtr timestamp)
    {
        if (timestamp == IntPtr.Zero)
            return;

        lock (_sync)
            _lastEventTimestamp = timestamp;
    }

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

                // Same-process multi-window short-circuit: avoid XConvertSelection UI-thread deadlock.
                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return inProcessData?.Text;

                return RequestExternalTextLocked(_clipboardAtom);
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
            _cachedPngBytes = null;
            AssertSelectionOwnershipLocked();
        }
    }

    /// <inheritdoc />
    public bool ContainsText()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.ContainsText();

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero)
                    return false;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.ContainsText();
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return false;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return !string.IsNullOrEmpty(inProcessData?.Text);

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked(_clipboardAtom);
                if (targets != null)
                {
                    return ContainsAnyTarget(targets, _utf8StringAtom, _textPlainUtf8Atom, _textPlainAtom, _stringAtom, _textAtom);
                }

                return !string.IsNullOrEmpty(RequestExternalTextLocked(_clipboardAtom));
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Reads plain text from the X11 <c>PRIMARY</c> selection (<c>XA_PRIMARY</c>, atom 1) used for
    /// Linux middle-click paste, with zero-deadlock same-process short-circuiting and offline in-memory fallback.
    /// </summary>
    public string? GetPrimarySelectionText()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _localPrimaryText;

            try
            {
                EnsureAtomsInitialized();

                IntPtr owner = X11Native.XGetSelectionOwner(_display, PrimarySelectionAtom);
                if (owner == _window)
                {
                    _ownsPrimarySelection = true;
                    return _localPrimaryText;
                }

                _ownsPrimarySelection = false;
                if (owner == IntPtr.Zero)
                    return null;

                // Same-process multi-window short-circuit: avoid XConvertSelection UI-thread deadlock.
                if (TryGetPrimaryProcessOwnedText(owner, out string? inProcessPrimary))
                    return inProcessPrimary;

                return RequestExternalTextLocked(PrimarySelectionAtom);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Writes plain text to the X11 <c>PRIMARY</c> selection (<c>XA_PRIMARY</c>, atom 1) for Linux
    /// middle-click paste, or releases <c>PRIMARY</c> ownership when <paramref name="text"/> is
    /// <see langword="null"/>. Falls back safely to in-memory storage when disconnected or non-Linux.
    /// </summary>
    public void SetPrimarySelectionText(string? text)
    {
        lock (_sync)
        {
            if (text == null)
            {
                _localPrimaryText = null;
                ClearPrimaryProcessOwnerIfMatches(_window);

                if (IsConnected && _ownsPrimarySelection)
                {
                    try
                    {
                        if (X11Native.XGetSelectionOwner(_display, PrimarySelectionAtom) == _window)
                        {
                            X11Native.XSetSelectionOwner(_display, PrimarySelectionAtom, IntPtr.Zero, _primaryOwnershipTimestamp);
                            X11Native.XFlush(_display);
                        }
                    }
                    catch
                    {
                        // Ignore X11 teardown / release errors.
                    }
                    finally
                    {
                        _ownsPrimarySelection = false;
                    }
                }
                else
                {
                    _ownsPrimarySelection = false;
                }

                return;
            }

            _localPrimaryText = text;
            if (!IsConnected)
                return;

            try
            {
                EnsureAtomsInitialized();
                if (TryClaimSelectionOwnershipLocked(PrimarySelectionAtom, out IntPtr claimedTimestamp))
                {
                    _ownsPrimarySelection = true;
                    _primaryOwnershipTimestamp = claimedTimestamp;
                    RegisterPrimaryProcessOwner(_window, _localPrimaryText);
                }
                else
                {
                    _ownsPrimarySelection = false;
                    ClearPrimaryProcessOwnerIfMatches(_window);
                }
            }
            catch
            {
                _ownsPrimarySelection = false;
                ClearPrimaryProcessOwnerIfMatches(_window);
            }
        }
    }

    /// <inheritdoc />
    public string? GetHtml()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.GetHtml();

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero || _textHtmlAtom == IntPtr.Zero)
                    return null;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.GetHtml();
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return null;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return inProcessData?.Html;

                byte[]? bytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _textHtmlAtom);
                return bytes != null ? DecodeHtmlPayload(bytes) : null;
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Writes HTML (<c>text/html</c>) content to the clipboard together with an optional plain-text fallback.
    /// Passing <see langword="null"/> for both parameters clears the clipboard.
    /// </summary>
    public void SetHtml(string? html, string? plainTextFallback = null)
    {
        if (html == null && plainTextFallback == null)
        {
            Clear();
            return;
        }

        lock (_sync)
        {
            if (html == null)
                _local.SetText(plainTextFallback!);
            else
                _local.SetHtml(html, plainTextFallback);

            _cachedPngBytes = null;
            AssertSelectionOwnershipLocked();
        }
    }

    /// <inheritdoc />
    public bool ContainsHtml()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.ContainsHtml();

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero || _textHtmlAtom == IntPtr.Zero)
                    return false;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.ContainsHtml();
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return false;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return !string.IsNullOrEmpty(inProcessData?.Html);

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked(_clipboardAtom);
                if (targets != null)
                    return targets.Contains(_textHtmlAtom);

                byte[]? htmlBytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _textHtmlAtom);
                return htmlBytes != null && htmlBytes.Length > 0;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Reads Rich Text Format (<c>text/rtf</c> / <c>application/rtf</c>) content from the clipboard,
    /// or returns <see langword="null"/> if unavailable.
    /// </summary>
    public string? GetRtf()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.GetDataObject()?.Rtf;

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero)
                    return null;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.GetDataObject()?.Rtf;
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return null;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return inProcessData?.Rtf;

                return RequestExternalRtfLocked();
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Writes Rich Text Format (<c>text/rtf</c> / <c>application/rtf</c>) content to the clipboard,
    /// optionally alongside a plain-text fallback. Passing <see langword="null"/> for both parameters
    /// clears the clipboard.
    /// </summary>
    public void SetRtf(string? rtf, string? plainTextFallback = null)
    {
        if (rtf == null && plainTextFallback == null)
        {
            Clear();
            return;
        }

        lock (_sync)
        {
            var data = new MacDataObject();
            if (rtf != null)
                data.Rtf = rtf;
            if (plainTextFallback != null)
                data.Text = plainTextFallback;

            _local.SetDataObject(data);
            _cachedPngBytes = null;
            AssertSelectionOwnershipLocked();
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> if the clipboard currently contains Rich Text Format
    /// (<c>text/rtf</c> / <c>application/rtf</c>) content.
    /// </summary>
    public bool ContainsRtf()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return !string.IsNullOrEmpty(_local.GetDataObject()?.Rtf);

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero)
                    return false;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return !string.IsNullOrEmpty(_local.GetDataObject()?.Rtf);
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return false;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return !string.IsNullOrEmpty(inProcessData?.Rtf);

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked(_clipboardAtom);
                if (targets != null)
                    return ContainsAnyTarget(targets, _textRtfAtom, _applicationRtfAtom);

                return !string.IsNullOrEmpty(RequestExternalRtfLocked());
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Reads raw <c>image/png</c> bytes from the clipboard, or returns <see langword="null"/> if unavailable.
    /// </summary>
    public byte[]? GetPngBytes()
    {
        lock (_sync)
        {
            if (!IsConnected)
            {
                byte[]? localPng = EnsureCachedPngBytesLocked();
                return localPng != null && localPng.Length > 0 ? CloneBytes(localPng) : null;
            }

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero || _imagePngAtom == IntPtr.Zero)
                    return null;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    byte[]? localPng = EnsureCachedPngBytesLocked();
                    return localPng != null && localPng.Length > 0 ? CloneBytes(localPng) : null;
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return null;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                {
                    byte[]? raw = inProcessData?.GetData<byte[]>(RawPngFormatKey);
                    if (raw != null && raw.Length > 0)
                        return CloneBytes(raw);

                    if (inProcessData?.Image != null)
                    {
                        byte[]? encoded = EncodeImageToPng(inProcessData.Image);
                        return encoded != null && encoded.Length > 0 ? encoded : null;
                    }

                    return null;
                }

                byte[]? pngBytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _imagePngAtom);
                return pngBytes != null && pngBytes.Length > 0 ? pngBytes : null;
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Writes raw <c>image/png</c> bytes directly to the clipboard, advertising <c>image/png</c> in
    /// <c>TARGETS</c> and serving the payload via direct transfer or outbound <c>INCR</c> when larger than
    /// <see cref="IncrThresholdBytes"/>. Passing <see langword="null"/> or an empty array clears the clipboard.
    /// </summary>
    public void SetPngBytes(byte[]? pngBytes)
    {
        if (pngBytes == null || pngBytes.Length == 0)
        {
            Clear();
            return;
        }

        byte[] copy = CloneBytes(pngBytes);
        lock (_sync)
        {
            var data = new MacDataObject();
            data.SetData(RawPngFormatKey, copy);
            if (HasPngSignature(copy))
                data.Image = MacImageSource.FromBytes(copy, "clipboard.png");

            _local.SetDataObject(data);
            _cachedPngBytes = copy;
            AssertSelectionOwnershipLocked();
        }
    }

    /// <inheritdoc />
    public MacImageSource? GetImage()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.GetImage();

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero || _imagePngAtom == IntPtr.Zero)
                    return null;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.GetImage();
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return null;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return inProcessData?.Image;

                byte[]? pngBytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _imagePngAtom);
                return DecodeImageFromPng(pngBytes);
            }
            catch
            {
                return null;
            }
        }
    }

    /// <inheritdoc />
    public void SetImage(MacImageSource image)
    {
        if (image == null)
        {
            Clear();
            return;
        }

        byte[]? encoded = EncodeImageToPng(image);
        lock (_sync)
        {
            _local.SetImage(image);
            _cachedPngBytes = encoded;
            AssertSelectionOwnershipLocked();
        }
    }

    /// <inheritdoc />
    public bool ContainsImage()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.ContainsImage() || (_cachedPngBytes != null && _cachedPngBytes.Length > 0);

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero || _imagePngAtom == IntPtr.Zero)
                    return false;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.ContainsImage() || (_cachedPngBytes != null && _cachedPngBytes.Length > 0);
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return false;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                {
                    return inProcessData?.Image != null ||
                           (inProcessData?.GetData<byte[]>(RawPngFormatKey) is byte[] raw && raw.Length > 0);
                }

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked(_clipboardAtom);
                return targets != null && targets.Contains(_imagePngAtom);
            }
            catch
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string>? GetFiles()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.GetFiles();

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero)
                    return null;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.GetFiles();
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return null;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return inProcessData?.Files;

                return RequestExternalFilesLocked();
            }
            catch
            {
                return null;
            }
        }
    }

    /// <inheritdoc />
    public void SetFiles(IEnumerable<string> paths)
    {
        if (paths == null)
        {
            Clear();
            return;
        }

        lock (_sync)
        {
            _local.SetFiles(paths);
            _cachedPngBytes = null;
            if (!_local.ContainsFiles())
            {
                ClearLocked();
                return;
            }

            AssertSelectionOwnershipLocked();
        }
    }

    /// <inheritdoc />
    public bool ContainsFiles()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.ContainsFiles();

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero)
                    return false;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.ContainsFiles();
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return false;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return inProcessData?.Files != null && inProcessData.Files.Count > 0;

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked(_clipboardAtom);
                if (targets != null)
                    return ContainsAnyTarget(targets, _textUriListAtom, _gnomeCopiedFilesAtom);

                IReadOnlyList<string>? files = RequestExternalFilesLocked();
                return files != null && files.Count > 0;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public MacDataObject? GetDataObject()
    {
        lock (_sync)
        {
            if (!IsConnected)
                return _local.GetDataObject();

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero)
                    return null;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.GetDataObject();
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return null;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return inProcessData != null && !inProcessData.IsEmpty ? inProcessData : null;

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked(_clipboardAtom);
                var data = new MacDataObject();

                if (targets == null || ContainsAnyTarget(targets, _textUriListAtom, _gnomeCopiedFilesAtom))
                {
                    IReadOnlyList<string>? files = RequestExternalFilesLocked();
                    if (files != null && files.Count > 0)
                        data.Files = files;
                }

                if (targets != null && targets.Contains(_imagePngAtom))
                {
                    byte[]? pngBytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _imagePngAtom);
                    if (pngBytes != null && pngBytes.Length > 0)
                    {
                        data.SetData(RawPngFormatKey, pngBytes);
                        MacImageSource? img = DecodeImageFromPng(pngBytes);
                        if (img != null)
                            data.Image = img;
                    }
                }

                if (targets != null && targets.Contains(_textHtmlAtom))
                {
                    byte[]? htmlBytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _textHtmlAtom);
                    if (htmlBytes != null)
                        data.Html = DecodeHtmlPayload(htmlBytes);
                }

                if (targets != null && ContainsAnyTarget(targets, _textRtfAtom, _applicationRtfAtom))
                {
                    string? rtf = RequestExternalRtfLocked();
                    if (rtf != null)
                        data.Rtf = rtf;
                }

                if (targets == null || ContainsAnyTarget(targets, _utf8StringAtom, _textPlainUtf8Atom, _textPlainAtom, _stringAtom, _textAtom))
                {
                    string? text = RequestExternalTextLocked(_clipboardAtom);
                    if (text != null)
                        data.Text = text;
                }

                return data.IsEmpty ? null : data;
            }
            catch
            {
                return null;
            }
        }
    }

    /// <inheritdoc />
    public void SetDataObject(MacDataObject data)
    {
        if (data == null || data.IsEmpty)
        {
            Clear();
            return;
        }

        byte[]? rawPng = data.GetData<byte[]>(RawPngFormatKey);
        byte[]? encodedPng = rawPng != null && rawPng.Length > 0
            ? CloneBytes(rawPng)
            : (data.Image != null ? EncodeImageToPng(data.Image) : null);

        lock (_sync)
        {
            _local.SetDataObject(data);
            _cachedPngBytes = encodedPng;
            AssertSelectionOwnershipLocked();
        }
    }

    /// <inheritdoc />
    public void Clear()
    {
        lock (_sync)
        {
            ClearLocked();
        }
    }

    /// <summary>
    /// Formats a list of local file paths into an RFC-2483 / RFC-8089 <c>text/uri-list</c> payload
    /// using <c>file://</c> URIs with UTF-8 percent encoding and <c>\r\n</c> line terminators.
    /// </summary>
    public static string EncodeFileUriList(IReadOnlyList<string>? paths)
    {
        if (paths == null || paths.Count == 0)
            return string.Empty;

        var sb = new StringBuilder();
        for (int i = 0; i < paths.Count; i++)
        {
            string raw = (paths[i] ?? string.Empty).Trim();
            if (raw.Length == 0)
                continue;

            if (raw.StartsWith("file://", StringComparison.OrdinalIgnoreCase))
            {
                sb.Append(raw);
                sb.Append("\r\n");
                continue;
            }

            string normalized = raw.Replace('\\', '/');
            sb.Append("file://");
            if (!normalized.StartsWith("/", StringComparison.Ordinal))
                sb.Append('/');

            byte[] utf8 = Encoding.UTF8.GetBytes(normalized);
            for (int b = 0; b < utf8.Length; b++)
            {
                byte value = utf8[b];
                if (IsUnreservedUriPathByte(value))
                {
                    sb.Append((char)value);
                }
                else
                {
                    sb.Append('%');
                    sb.Append(value.ToString("X2", CultureInfo.InvariantCulture));
                }
            }

            sb.Append("\r\n");
        }

        return sb.ToString();
    }

    /// <summary>
    /// Encodes a <see cref="MacImageSource"/> (raw premultiplied BGRA pixels or encoded image bytes)
    /// into lossless PNG bytes via SkiaSharp for <c>image/png</c> clipboard transfers.
    /// </summary>
    public static byte[]? EncodeImageToPng(MacImageSource? image)
    {
        if (image == null)
            return null;

        try
        {
            if (image.IsEncoded && image.EncodedBytes != null && image.EncodedBytes.Length > 0)
            {
                if (HasPngSignature(image.EncodedBytes))
                {
                    byte[] copy = new byte[image.EncodedBytes.Length];
                    Buffer.BlockCopy(image.EncodedBytes, 0, copy, 0, copy.Length);
                    return copy;
                }

                using SKData? srcData = SKData.CreateCopy(image.EncodedBytes);
                if (srcData == null)
                    return null;
                using SKImage? decoded = SKImage.FromEncodedData(srcData);
                if (decoded == null)
                    return null;
                using SKData? pngData = decoded.Encode(SKEncodedImageFormat.Png, 100);
                return pngData?.ToArray();
            }

            if (image.IsRawBgra && image.BgraPixels != null && image.PixelWidth > 0 && image.PixelHeight > 0)
            {
                long required = (long)image.PixelWidth * image.PixelHeight * 4L;
                if (image.BgraPixels.Length < required)
                    return null;

                var info = new SKImageInfo(image.PixelWidth, image.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
                using SKData? pixelData = SKData.CreateCopy(image.BgraPixels);
                if (pixelData == null)
                    return null;
                using SKImage? skImage = SKImage.FromPixels(info, pixelData, info.RowBytes);
                if (skImage == null)
                    return null;
                using SKData? pngData = skImage.Encode(SKEncodedImageFormat.Png, 100);
                return pngData?.ToArray();
            }
        }
        catch
        {
        }

        return null;
    }

    /// <summary>
    /// Validates and decodes an <c>image/png</c> byte payload via SkiaSharp into a <see cref="MacImageSource"/>.
    /// </summary>
    public static MacImageSource? DecodeImageFromPng(byte[]? pngBytes)
    {
        if (pngBytes == null || pngBytes.Length == 0)
            return null;

        try
        {
            using SKData? data = SKData.CreateCopy(pngBytes);
            if (data == null)
                return null;

            using SKImage? decoded = SKImage.FromEncodedData(data);
            if (decoded == null || decoded.Width <= 0 || decoded.Height <= 0)
                return null;

            return MacImageSource.FromBytes(pngBytes, "clipboard.png");
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Splits a binary payload into deterministic chunks suitable for ICCCM §2.7.2 outbound <c>INCR</c>
    /// streaming. <paramref name="chunkSize"/> is clamped to <c>[1024..1048576]</c> bytes (1 KB – 1 MB).
    /// Returns an empty list for <see langword="null"/> or empty payloads.
    /// </summary>
    public static IReadOnlyList<byte[]> SplitIntoIncrChunks(byte[]? data, int chunkSize = IncrThresholdBytes)
    {
        if (data == null || data.Length == 0)
            return Array.Empty<byte[]>();

        int clampedChunkSize = chunkSize;
        if (clampedChunkSize < MinIncrChunkSize)
            clampedChunkSize = MinIncrChunkSize;
        else if (clampedChunkSize > MaxIncrChunkSize)
            clampedChunkSize = MaxIncrChunkSize;

        int totalLength = data.Length;
        int chunkCount = ((totalLength - 1) / clampedChunkSize) + 1;
        var chunks = new byte[chunkCount][];

        int offset = 0;
        for (int i = 0; i < chunkCount; i++)
        {
            int remaining = totalLength - offset;
            int sliceLength = remaining < clampedChunkSize ? remaining : clampedChunkSize;
            byte[] slice = new byte[sliceLength];
            Buffer.BlockCopy(data, offset, slice, 0, sliceLength);
            chunks[i] = slice;
            offset += sliceLength;
        }

        return chunks;
    }

    /// <summary>
    /// Returns the deterministic ordered list of X11 ICCCM <c>TARGETS</c> atom names advertised for
    /// the specified clipboard content flags, including mandatory <c>TARGETS</c> and <c>TIMESTAMP</c>
    /// meta-targets plus matching UTF-8/plain-text, HTML, RTF, and PNG MIME targets.
    /// </summary>
    public static IReadOnlyList<string> GetDefaultAdvertisedTargets(bool hasText, bool hasHtml, bool hasRtf, bool hasPng)
    {
        var targets = new List<string>(11)
        {
            "TARGETS",
            "TIMESTAMP"
        };

        if (hasText)
        {
            targets.Add("UTF8_STRING");
            targets.Add("text/plain;charset=utf-8");
            targets.Add("text/plain");
            targets.Add("STRING");
            targets.Add("TEXT");
        }

        if (hasHtml)
            targets.Add("text/html");

        if (hasRtf)
        {
            targets.Add("text/rtf");
            targets.Add("application/rtf");
        }

        if (hasPng)
            targets.Add("image/png");

        return targets;
    }

    /// <summary>
    /// Processes an incoming X11 <c>SelectionRequest</c> event for <c>CLIPBOARD</c> or <c>PRIMARY</c>,
    /// serving <c>TARGETS</c>, <c>TIMESTAMP</c>, <c>UTF8_STRING</c>, <c>text/plain</c>, <c>STRING</c>,
    /// <c>TEXT</c>, <c>text/html</c>, <c>text/rtf</c>, <c>application/rtf</c>, <c>image/png</c>,
    /// <c>text/uri-list</c>, and <c>x-special/gnome-copied-files</c> (automatically initiating ICCCM
    /// outbound <c>INCR</c> streaming when the payload exceeds <see cref="IncrThresholdBytes"/>) and
    /// sending the corresponding ICCCM <c>SelectionNotify</c> reply.
    /// </summary>
    public void HandleSelectionRequest(ref X11Native.XSelectionRequestEvent request)
    {
        if (!IsConnected)
            return;

        lock (_sync)
        {
            HandleSelectionRequestLocked(ref request);
        }
    }

    /// <summary>
    /// Processes an incoming X11 <c>PropertyNotify</c> event to advance active outbound <c>INCR</c>
    /// large-payload transfers when requestors acknowledge chunks via <c>PropertyDelete</c>.
    /// Returns <see langword="true"/> if the event advanced or terminated an active outbound <c>INCR</c> transfer.
    /// </summary>
    public bool HandlePropertyNotify(ref X11Native.XPropertyEvent propertyEvent)
    {
        if (!IsConnected)
            return false;

        lock (_sync)
        {
            return HandlePropertyNotifyLocked(ref propertyEvent);
        }
    }

    /// <summary>
    /// Processes an incoming X11 <c>SelectionClear</c> event when another application takes
    /// <c>CLIPBOARD</c> or <c>PRIMARY</c> ownership.
    /// </summary>
    public void HandleSelectionClear(ref X11Native.XSelectionClearEvent clearEvent)
    {
        lock (_sync)
        {
            HandleSelectionClearLocked(ref clearEvent);
        }
    }

    /// <summary>
    /// Hands off currently owned <c>CLIPBOARD</c> content to a running Freedesktop <c>CLIPBOARD_MANAGER</c>
    /// via <c>SAVE_TARGETS</c>, pumping incoming <c>SelectionRequest</c> and outbound <c>INCR</c>
    /// <c>PropertyNotify</c> events until <c>SelectionNotify</c> arrives or <paramref name="timeoutMs"/> elapses,
    /// so copied content survives application exit. Safely no-ops when disconnected, non-Linux, or not owning
    /// <c>CLIPBOARD</c>.
    /// </summary>
    public void FlushToClipboardManager(int timeoutMs = DefaultClipboardManagerFlushTimeoutMs)
    {
        if (!IsConnected)
            return;

        lock (_sync)
        {
            FlushToClipboardManagerLocked(timeoutMs);
        }
    }

    /// <summary>
    /// Hands off owned <c>CLIPBOARD</c> content to <c>CLIPBOARD_MANAGER</c> (if present), releases any
    /// owned X11 <c>CLIPBOARD</c> and <c>PRIMARY</c> selections, and cleans up active outbound <c>INCR</c>
    /// transfers.
    /// </summary>
    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            try
            {
                if (HasNativeDisplay && _ownsSelection)
                    FlushToClipboardManagerLocked(DefaultClipboardManagerFlushTimeoutMs);
            }
            catch
            {
                // Ignore best-effort CLIPBOARD_MANAGER handoff failure during teardown.
            }
            finally
            {
                ReleaseSelectionsAndTransfersLocked();
                _disposed = true;
            }
        }
    }

    internal void ReleaseSelectionIfOwned()
    {
        lock (_sync)
        {
            if (_disposed)
                return;

            try
            {
                if (HasNativeDisplay && _ownsSelection)
                    FlushToClipboardManagerLocked(DefaultClipboardManagerFlushTimeoutMs);
            }
            catch
            {
                // Ignore best-effort CLIPBOARD_MANAGER handoff failure during window teardown.
            }
            finally
            {
                ReleaseSelectionsAndTransfersLocked();
            }
        }
    }

    internal static void RegisterProcessOwner(IntPtr ownerWindow, MacDataObject? data)
    {
        if (ownerWindow == IntPtr.Zero)
            return;

        MacDataObject? snapshot = data?.Clone();
        lock (s_processOwnerSync)
        {
            if (snapshot == null || snapshot.IsEmpty)
            {
                if (s_processOwnerWindow == ownerWindow)
                {
                    s_processOwnerWindow = IntPtr.Zero;
                    s_processOwnerData = null;
                }
                return;
            }

            s_processOwnerWindow = ownerWindow;
            s_processOwnerData = snapshot;
        }
    }

    internal static void ClearProcessOwnerIfMatches(IntPtr ownerWindow)
    {
        if (ownerWindow == IntPtr.Zero)
            return;

        lock (s_processOwnerSync)
        {
            if (s_processOwnerWindow == ownerWindow)
            {
                s_processOwnerWindow = IntPtr.Zero;
                s_processOwnerData = null;
            }
        }
    }

    internal static bool TryGetProcessOwnedData(IntPtr ownerWindow, out MacDataObject? data)
    {
        if (ownerWindow == IntPtr.Zero)
        {
            data = null;
            return false;
        }

        lock (s_processOwnerSync)
        {
            if (s_processOwnerWindow == ownerWindow && s_processOwnerData != null)
            {
                data = s_processOwnerData.Clone();
                return true;
            }
        }

        data = null;
        return false;
    }

    internal static void RegisterPrimaryProcessOwner(IntPtr ownerWindow, string? text)
    {
        if (ownerWindow == IntPtr.Zero)
            return;

        lock (s_processOwnerSync)
        {
            if (text == null)
            {
                if (s_primaryProcessOwnerWindow == ownerWindow)
                {
                    s_primaryProcessOwnerWindow = IntPtr.Zero;
                    s_primaryProcessOwnerText = null;
                }
                return;
            }

            s_primaryProcessOwnerWindow = ownerWindow;
            s_primaryProcessOwnerText = text;
        }
    }

    internal static void ClearPrimaryProcessOwnerIfMatches(IntPtr ownerWindow)
    {
        if (ownerWindow == IntPtr.Zero)
            return;

        lock (s_processOwnerSync)
        {
            if (s_primaryProcessOwnerWindow == ownerWindow)
            {
                s_primaryProcessOwnerWindow = IntPtr.Zero;
                s_primaryProcessOwnerText = null;
            }
        }
    }

    internal static bool TryGetPrimaryProcessOwnedText(IntPtr ownerWindow, out string? text)
    {
        if (ownerWindow == IntPtr.Zero)
        {
            text = null;
            return false;
        }

        lock (s_processOwnerSync)
        {
            if (s_primaryProcessOwnerWindow == ownerWindow && s_primaryProcessOwnerText != null)
            {
                text = s_primaryProcessOwnerText;
                return true;
            }
        }

        text = null;
        return false;
    }

    private void HandleSelectionRequestLocked(ref X11Native.XSelectionRequestEvent request)
    {
        try
        {
            EnsureAtomsInitialized();
            EvictStaleOutboundIncrTransfersLocked();

            if (request.time != IntPtr.Zero)
                _lastEventTimestamp = request.time;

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

            if (request.requestor != IntPtr.Zero && targetProperty != IntPtr.Zero)
            {
                if (_clipboardAtom != IntPtr.Zero && request.selection == _clipboardAtom)
                {
                    if (_targetsAtom != IntPtr.Zero && request.target == _targetsAtom)
                    {
                        if (WriteSupportedTargetsLocked(request.requestor, targetProperty))
                            notify.SelectionEvent.property = targetProperty;
                    }
                    else if (_timestampAtom != IntPtr.Zero && request.target == _timestampAtom)
                    {
                        if (WriteSingleCard32Property(
                                request.requestor,
                                targetProperty,
                                new IntPtr(XA_INTEGER),
                                _ownershipTimestamp))
                        {
                            notify.SelectionEvent.property = targetProperty;
                        }
                    }
                    else if (IsTextTargetAtom(request.target))
                    {
                        string? text = _local.GetText();
                        if (text != null)
                        {
                            bool useLatin1 = request.target == _stringAtom;
                            byte[] payload = useLatin1 ? EncodeLatin1(text) : Encoding.UTF8.GetBytes(text);
                            IntPtr propertyType = request.target == _textAtom
                                ? (_utf8StringAtom != IntPtr.Zero ? _utf8StringAtom : _stringAtom)
                                : request.target;

                            if (WritePayloadOrBeginIncrLocked(request.requestor, targetProperty, propertyType, payload))
                                notify.SelectionEvent.property = targetProperty;
                        }
                    }
                    else if (_textHtmlAtom != IntPtr.Zero && request.target == _textHtmlAtom)
                    {
                        string? html = _local.GetHtml();
                        if (html != null)
                        {
                            byte[] payload = Encoding.UTF8.GetBytes(html);
                            if (WritePayloadOrBeginIncrLocked(request.requestor, targetProperty, _textHtmlAtom, payload))
                                notify.SelectionEvent.property = targetProperty;
                        }
                    }
                    else if ((_textRtfAtom != IntPtr.Zero && request.target == _textRtfAtom) ||
                             (_applicationRtfAtom != IntPtr.Zero && request.target == _applicationRtfAtom))
                    {
                        string? rtf = _local.GetDataObject()?.Rtf;
                        if (rtf != null)
                        {
                            byte[] payload = Encoding.UTF8.GetBytes(rtf);
                            if (WritePayloadOrBeginIncrLocked(request.requestor, targetProperty, request.target, payload))
                                notify.SelectionEvent.property = targetProperty;
                        }
                    }
                    else if (_imagePngAtom != IntPtr.Zero && request.target == _imagePngAtom)
                    {
                        byte[]? pngBytes = EnsureCachedPngBytesLocked();
                        if (pngBytes != null && pngBytes.Length > 0 &&
                            WritePayloadOrBeginIncrLocked(request.requestor, targetProperty, _imagePngAtom, pngBytes))
                        {
                            notify.SelectionEvent.property = targetProperty;
                        }
                    }
                    else if (_textUriListAtom != IntPtr.Zero && request.target == _textUriListAtom)
                    {
                        IReadOnlyList<string>? files = _local.GetFiles();
                        if (files != null && files.Count > 0)
                        {
                            byte[] payload = Encoding.UTF8.GetBytes(EncodeFileUriList(files));
                            if (WritePayloadOrBeginIncrLocked(request.requestor, targetProperty, _textUriListAtom, payload))
                                notify.SelectionEvent.property = targetProperty;
                        }
                    }
                    else if (_gnomeCopiedFilesAtom != IntPtr.Zero && request.target == _gnomeCopiedFilesAtom)
                    {
                        IReadOnlyList<string>? files = _local.GetFiles();
                        if (files != null && files.Count > 0)
                        {
                            string uriList = EncodeFileUriList(files).Replace("\r\n", "\n").TrimEnd('\n');
                            byte[] payload = Encoding.UTF8.GetBytes("copy\n" + uriList);
                            if (WritePayloadOrBeginIncrLocked(request.requestor, targetProperty, _gnomeCopiedFilesAtom, payload))
                                notify.SelectionEvent.property = targetProperty;
                        }
                    }
                }
                else if (request.selection == PrimarySelectionAtom)
                {
                    if (_targetsAtom != IntPtr.Zero && request.target == _targetsAtom)
                    {
                        if (WritePrimarySupportedTargetsLocked(request.requestor, targetProperty))
                            notify.SelectionEvent.property = targetProperty;
                    }
                    else if (_timestampAtom != IntPtr.Zero && request.target == _timestampAtom)
                    {
                        if (WriteSingleCard32Property(
                                request.requestor,
                                targetProperty,
                                new IntPtr(XA_INTEGER),
                                _primaryOwnershipTimestamp))
                        {
                            notify.SelectionEvent.property = targetProperty;
                        }
                    }
                    else if (IsTextTargetAtom(request.target))
                    {
                        if (_localPrimaryText != null)
                        {
                            bool useLatin1 = request.target == _stringAtom;
                            byte[] payload = useLatin1 ? EncodeLatin1(_localPrimaryText) : Encoding.UTF8.GetBytes(_localPrimaryText);
                            IntPtr propertyType = request.target == _textAtom
                                ? (_utf8StringAtom != IntPtr.Zero ? _utf8StringAtom : _stringAtom)
                                : request.target;

                            if (WritePayloadOrBeginIncrLocked(request.requestor, targetProperty, propertyType, payload))
                                notify.SelectionEvent.property = targetProperty;
                        }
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

    private bool HandlePropertyNotifyLocked(ref X11Native.XPropertyEvent propertyEvent)
    {
        if (propertyEvent.time != IntPtr.Zero)
            _lastEventTimestamp = propertyEvent.time;

        if (_activeOutboundIncrTransfers.Count == 0)
            return false;

        EvictStaleOutboundIncrTransfersLocked();

        var key = new OutboundIncrKey(propertyEvent.window, propertyEvent.atom);
        if (!_activeOutboundIncrTransfers.TryGetValue(key, out OutboundIncrTransfer? transfer))
            return false;

        if (propertyEvent.state != PropertyDelete)
            return false;

        try
        {
            if (transfer.NextChunkIndex < transfer.Chunks.Count)
            {
                byte[] chunk = transfer.Chunks[transfer.NextChunkIndex];
                if (!WriteBytesProperty(transfer.Window, transfer.Property, transfer.Target, chunk))
                {
                    RemoveOutboundIncrTransferLocked(key);
                    return true;
                }

                transfer.NextChunkIndex++;
                transfer.LastActivityTimestamp = Stopwatch.GetTimestamp();
                X11Native.XFlush(_display);
                return true;
            }

            // ICCCM §2.7.2: terminate the INCR transaction by writing a 0-length property.
            WriteBytesProperty(transfer.Window, transfer.Property, transfer.Target, Array.Empty<byte>());
            X11Native.XFlush(_display);
            RemoveOutboundIncrTransferLocked(key);
            return true;
        }
        catch
        {
            RemoveOutboundIncrTransferLocked(key);
            return true;
        }
    }

    private void HandleSelectionClearLocked(ref X11Native.XSelectionClearEvent clearEvent)
    {
        if (clearEvent.time != IntPtr.Zero)
            _lastEventTimestamp = clearEvent.time;

        if (clearEvent.selection == PrimarySelectionAtom)
        {
            _ownsPrimarySelection = false;
            ClearPrimaryProcessOwnerIfMatches(_window);
        }
        else if (_clipboardAtom == IntPtr.Zero || clearEvent.selection == _clipboardAtom)
        {
            _ownsSelection = false;
            ClearProcessOwnerIfMatches(_window);
        }
    }

    private void FlushToClipboardManagerLocked(int timeoutMs)
    {
        if (!HasNativeDisplay || !_ownsSelection)
            return;

        if (timeoutMs < 0)
            timeoutMs = 0;
        else if (timeoutMs > MaxClipboardManagerFlushTimeoutMs)
            timeoutMs = MaxClipboardManagerFlushTimeoutMs;

        try
        {
            EnsureAtomsInitialized();
            if (_clipboardAtom == IntPtr.Zero ||
                _clipboardManagerAtom == IntPtr.Zero ||
                _saveTargetsAtom == IntPtr.Zero)
            {
                return;
            }

            if (X11Native.XGetSelectionOwner(_display, _clipboardAtom) != _window)
            {
                _ownsSelection = false;
                ClearProcessOwnerIfMatches(_window);
                return;
            }

            IntPtr managerOwner = X11Native.XGetSelectionOwner(_display, _clipboardManagerAtom);
            if (managerOwner == IntPtr.Zero || managerOwner == _window)
                return;

            List<IntPtr> saveTargets = BuildSaveTargetAtomsLocked();
            if (saveTargets.Count == 0)
                return;

            IntPtr saveProperty = IntPtr.Zero;
            if (_saveTargetsPropertyAtom != IntPtr.Zero &&
                WriteAtomArrayProperty(_window, _saveTargetsPropertyAtom, saveTargets))
            {
                saveProperty = _saveTargetsPropertyAtom;
            }

            X11Native.XConvertSelection(
                _display,
                _clipboardManagerAtom,
                _saveTargetsAtom,
                saveProperty,
                _window,
                _ownershipTimestamp);
            X11Native.XFlush(_display);

            List<X11Native.XEvent>? deferredEvents = null;
            var timer = Stopwatch.StartNew();

            try
            {
                while (timer.ElapsedMilliseconds < timeoutMs)
                {
                    bool handledAny = false;

                    while (X11Native.XCheckTypedWindowEvent(_display, _window, X11Native.SelectionRequest, out X11Native.XEvent reqEv))
                    {
                        if (reqEv.SelectionRequestEvent.selection == _clipboardAtom ||
                            reqEv.SelectionRequestEvent.selection == PrimarySelectionAtom)
                        {
                            HandleSelectionRequestLocked(ref reqEv.SelectionRequestEvent);
                            handledAny = true;
                        }
                        else
                        {
                            deferredEvents ??= new List<X11Native.XEvent>(4);
                            deferredEvents.Add(reqEv);
                        }
                    }

                    if (_activeOutboundIncrTransfers.Count > 0)
                    {
                        EvictStaleOutboundIncrTransfersLocked();
                        if (_activeOutboundIncrTransfers.Count > 0)
                        {
                            List<IntPtr> incrWindows = CollectActiveIncrWindowsLocked();
                            for (int i = 0; i < incrWindows.Count; i++)
                            {
                                IntPtr reqWin = incrWindows[i];
                                while (X11Native.XCheckTypedWindowEvent(_display, reqWin, X11Native.PropertyNotify, out X11Native.XEvent propEv))
                                {
                                    if (HandlePropertyNotifyLocked(ref propEv.PropertyEvent))
                                    {
                                        handledAny = true;
                                    }
                                    else if (reqWin == _window)
                                    {
                                        deferredEvents ??= new List<X11Native.XEvent>(4);
                                        deferredEvents.Add(propEv);
                                    }
                                }
                            }
                        }
                    }

                    while (X11Native.XCheckTypedWindowEvent(_display, _window, X11Native.SelectionClear, out X11Native.XEvent clearEv))
                    {
                        if (clearEv.SelectionClearEvent.selection == _clipboardAtom ||
                            clearEv.SelectionClearEvent.selection == PrimarySelectionAtom)
                        {
                            HandleSelectionClearLocked(ref clearEv.SelectionClearEvent);
                            handledAny = true;
                        }
                        else
                        {
                            deferredEvents ??= new List<X11Native.XEvent>(4);
                            deferredEvents.Add(clearEv);
                        }
                    }

                    bool completed = false;
                    while (X11Native.XCheckTypedWindowEvent(_display, _window, X11Native.SelectionNotify, out X11Native.XEvent notifyEv))
                    {
                        if (notifyEv.SelectionEvent.time != IntPtr.Zero)
                            _lastEventTimestamp = notifyEv.SelectionEvent.time;

                        if (notifyEv.SelectionEvent.selection == _clipboardManagerAtom)
                        {
                            completed = true;
                            break;
                        }

                        deferredEvents ??= new List<X11Native.XEvent>(4);
                        deferredEvents.Add(notifyEv);
                    }

                    if (completed)
                        break;

                    if (!handledAny)
                        Thread.Sleep(ExternalSelectionPollDelayMs);
                }
            }
            finally
            {
                if (saveProperty != IntPtr.Zero)
                {
                    try
                    {
                        X11Native.XDeleteProperty(_display, _window, saveProperty);
                        X11Native.XFlush(_display);
                    }
                    catch
                    {
                    }
                }

                PutBackDeferredEvents(deferredEvents);
            }
        }
        catch
        {
            // Ignore clipboard manager handoff failures on exit.
        }
    }

    private void ReleaseSelectionsAndTransfersLocked()
    {
        ClearProcessOwnerIfMatches(_window);
        ClearPrimaryProcessOwnerIfMatches(_window);
        ClearAllOutboundIncrTransfersLocked();

        if (!HasNativeDisplay)
        {
            _ownsSelection = false;
            _ownsPrimarySelection = false;
            return;
        }

        try
        {
            bool flushed = false;
            if (_ownsSelection && _clipboardAtom != IntPtr.Zero)
            {
                if (X11Native.XGetSelectionOwner(_display, _clipboardAtom) == _window)
                {
                    X11Native.XSetSelectionOwner(_display, _clipboardAtom, IntPtr.Zero, _ownershipTimestamp);
                    flushed = true;
                }
            }

            if (_ownsPrimarySelection)
            {
                if (X11Native.XGetSelectionOwner(_display, PrimarySelectionAtom) == _window)
                {
                    X11Native.XSetSelectionOwner(_display, PrimarySelectionAtom, IntPtr.Zero, _primaryOwnershipTimestamp);
                    flushed = true;
                }
            }

            if (flushed)
                X11Native.XFlush(_display);
        }
        catch
        {
            // Ignore teardown failure.
        }
        finally
        {
            _ownsSelection = false;
            _ownsPrimarySelection = false;
        }
    }

    private void ClearLocked()
    {
        _local.Clear();
        _cachedPngBytes = null;
        ClearProcessOwnerIfMatches(_window);

        if (!IsConnected)
            return;

        try
        {
            if (_ownsSelection && _clipboardAtom != IntPtr.Zero)
            {
                if (X11Native.XGetSelectionOwner(_display, _clipboardAtom) == _window)
                {
                    X11Native.XSetSelectionOwner(_display, _clipboardAtom, IntPtr.Zero, _ownershipTimestamp);
                    X11Native.XFlush(_display);
                }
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

    private void AssertSelectionOwnershipLocked()
    {
        if (!IsConnected)
            return;

        try
        {
            EnsureAtomsInitialized();
            if (_clipboardAtom == IntPtr.Zero)
                return;

            if (TryClaimSelectionOwnershipLocked(_clipboardAtom, out IntPtr claimedTimestamp))
            {
                _ownsSelection = true;
                _ownershipTimestamp = claimedTimestamp;
                RegisterProcessOwner(_window, _local.GetDataObject());
            }
            else
            {
                _ownsSelection = false;
                ClearProcessOwnerIfMatches(_window);
            }
        }
        catch
        {
            _ownsSelection = false;
            ClearProcessOwnerIfMatches(_window);
        }
    }

    private bool TryClaimSelectionOwnershipLocked(IntPtr selectionAtom, out IntPtr claimedTimestamp)
    {
        IntPtr ts = _lastEventTimestamp;
        X11Native.XSetSelectionOwner(_display, selectionAtom, _window, ts);
        X11Native.XFlush(_display);

        if (X11Native.XGetSelectionOwner(_display, selectionAtom) == _window)
        {
            claimedTimestamp = ts;
            return true;
        }

        // If the cached X11 event timestamp was rejected as stale by the X server, retry with CurrentTime.
        if (ts != IntPtr.Zero)
        {
            ts = new IntPtr(X11Native.CurrentTime);
            X11Native.XSetSelectionOwner(_display, selectionAtom, _window, ts);
            X11Native.XFlush(_display);

            if (X11Native.XGetSelectionOwner(_display, selectionAtom) == _window)
            {
                claimedTimestamp = ts;
                return true;
            }
        }

        claimedTimestamp = new IntPtr(X11Native.CurrentTime);
        return false;
    }

    private void EnsureAtomsInitialized()
    {
        if (_atomsInitialized || !HasNativeDisplay)
            return;

        _clipboardAtom = X11Native.XInternAtom(_display, "CLIPBOARD", false);
        _clipboardManagerAtom = X11Native.XInternAtom(_display, "CLIPBOARD_MANAGER", false);
        _saveTargetsAtom = X11Native.XInternAtom(_display, "SAVE_TARGETS", false);
        _saveTargetsPropertyAtom = X11Native.XInternAtom(_display, "MACUI_SAVE_TARGETS", false);
        _targetsAtom = X11Native.XInternAtom(_display, "TARGETS", false);
        _timestampAtom = X11Native.XInternAtom(_display, "TIMESTAMP", false);
        _utf8StringAtom = X11Native.XInternAtom(_display, "UTF8_STRING", false);
        _textPlainUtf8Atom = X11Native.XInternAtom(_display, "text/plain;charset=utf-8", false);
        _textPlainAtom = X11Native.XInternAtom(_display, "text/plain", false);
        _stringAtom = new IntPtr(X11Native.XA_STRING);
        _textAtom = X11Native.XInternAtom(_display, "TEXT", false);
        _textHtmlAtom = X11Native.XInternAtom(_display, "text/html", false);
        _textRtfAtom = X11Native.XInternAtom(_display, "text/rtf", false);
        _applicationRtfAtom = X11Native.XInternAtom(_display, "application/rtf", false);
        _imagePngAtom = X11Native.XInternAtom(_display, "image/png", false);
        _textUriListAtom = X11Native.XInternAtom(_display, "text/uri-list", false);
        _gnomeCopiedFilesAtom = X11Native.XInternAtom(_display, "x-special/gnome-copied-files", false);
        _incrAtom = X11Native.XInternAtom(_display, "INCR", false);
        _transferPropertyAtom = X11Native.XInternAtom(_display, "MACUI_CLIPBOARD_DATA", false);
        _atomsInitialized = true;
    }

    private byte[]? EnsureCachedPngBytesLocked()
    {
        if (_cachedPngBytes != null && _cachedPngBytes.Length > 0)
            return _cachedPngBytes;

        byte[]? raw = _local.GetDataObject()?.GetData<byte[]>(RawPngFormatKey);
        if (raw != null && raw.Length > 0)
        {
            _cachedPngBytes = CloneBytes(raw);
            return _cachedPngBytes;
        }

        MacImageSource? img = _local.GetImage();
        if (img == null)
            return null;

        _cachedPngBytes = EncodeImageToPng(img);
        return _cachedPngBytes;
    }

    private bool IsTextTargetAtom(IntPtr target)
    {
        if (target == IntPtr.Zero)
            return false;

        return target == _utf8StringAtom ||
               target == _textPlainUtf8Atom ||
               target == _textPlainAtom ||
               target == _stringAtom ||
               target == _textAtom;
    }

    private List<IntPtr> BuildSaveTargetAtomsLocked()
    {
        var targets = new List<IntPtr>(12);
        void AddIfNonZero(IntPtr atom)
        {
            if (atom != IntPtr.Zero && !targets.Contains(atom))
                targets.Add(atom);
        }

        if (_local.GetText() != null)
        {
            AddIfNonZero(_utf8StringAtom);
            AddIfNonZero(_textPlainUtf8Atom);
            AddIfNonZero(_textPlainAtom);
            AddIfNonZero(_stringAtom);
            AddIfNonZero(_textAtom);
        }

        if (_local.GetHtml() != null)
            AddIfNonZero(_textHtmlAtom);

        if (_local.GetDataObject()?.Rtf != null)
        {
            AddIfNonZero(_textRtfAtom);
            AddIfNonZero(_applicationRtfAtom);
        }

        byte[]? pngBytes = EnsureCachedPngBytesLocked();
        if (pngBytes != null && pngBytes.Length > 0)
            AddIfNonZero(_imagePngAtom);

        if (_local.ContainsFiles())
        {
            AddIfNonZero(_textUriListAtom);
            AddIfNonZero(_gnomeCopiedFilesAtom);
        }

        return targets;
    }

    private bool WriteSupportedTargetsLocked(IntPtr requestor, IntPtr property)
    {
        var targets = new List<IntPtr>(14);
        void AddIfNonZero(IntPtr atom)
        {
            if (atom != IntPtr.Zero && !targets.Contains(atom))
                targets.Add(atom);
        }

        AddIfNonZero(_targetsAtom);
        AddIfNonZero(_timestampAtom);

        List<IntPtr> dataTargets = BuildSaveTargetAtomsLocked();
        for (int i = 0; i < dataTargets.Count; i++)
            AddIfNonZero(dataTargets[i]);

        return WriteAtomArrayProperty(requestor, property, targets);
    }

    private bool WritePrimarySupportedTargetsLocked(IntPtr requestor, IntPtr property)
    {
        var targets = new List<IntPtr>(8);
        void AddIfNonZero(IntPtr atom)
        {
            if (atom != IntPtr.Zero && !targets.Contains(atom))
                targets.Add(atom);
        }

        AddIfNonZero(_targetsAtom);
        AddIfNonZero(_timestampAtom);

        if (_localPrimaryText != null)
        {
            AddIfNonZero(_utf8StringAtom);
            AddIfNonZero(_textPlainUtf8Atom);
            AddIfNonZero(_textPlainAtom);
            AddIfNonZero(_stringAtom);
            AddIfNonZero(_textAtom);
        }

        return WriteAtomArrayProperty(requestor, property, targets);
    }

    private bool WriteAtomArrayProperty(IntPtr window, IntPtr property, List<IntPtr> atoms)
    {
        if (atoms.Count == 0)
            return false;

        IntPtr[] atomArray = atoms.ToArray();
        IntPtr mem = Marshal.AllocHGlobal(atomArray.Length * IntPtr.Size);
        try
        {
            Marshal.Copy(atomArray, 0, mem, atomArray.Length);
            X11Native.XChangeProperty(
                _display,
                window,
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

    private bool WriteSingleCard32Property(IntPtr window, IntPtr property, IntPtr typeAtom, IntPtr value)
    {
        IntPtr mem = Marshal.AllocHGlobal(IntPtr.Size);
        try
        {
            Marshal.WriteIntPtr(mem, value);
            X11Native.XChangeProperty(
                _display,
                window,
                property,
                typeAtom,
                32,
                X11Native.PropModeReplace,
                mem,
                1);
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }
    }

    private bool WritePayloadOrBeginIncrLocked(IntPtr requestor, IntPtr targetProperty, IntPtr propertyType, byte[] payload)
    {
        if (payload.Length > IncrThresholdBytes && _incrAtom != IntPtr.Zero)
            return BeginOutboundIncrTransferLocked(requestor, targetProperty, propertyType, payload);

        return WriteBytesProperty(requestor, targetProperty, propertyType, payload);
    }

    private bool BeginOutboundIncrTransferLocked(
        IntPtr requestor,
        IntPtr targetProperty,
        IntPtr propertyType,
        byte[] payload)
    {
        if (_incrAtom == IntPtr.Zero || requestor == IntPtr.Zero || targetProperty == IntPtr.Zero)
            return false;

        IReadOnlyList<byte[]> chunks = SplitIntoIncrChunks(payload, IncrThresholdBytes);
        if (chunks.Count == 0)
            return WriteBytesProperty(requestor, targetProperty, propertyType, Array.Empty<byte>());

        EvictStaleOutboundIncrTransfersLocked();

        var key = new OutboundIncrKey(requestor, targetProperty);
        if (_activeOutboundIncrTransfers.ContainsKey(key))
            RemoveOutboundIncrTransferLocked(key);

        if (_activeOutboundIncrTransfers.Count >= MaxActiveOutboundIncrTransfers)
            EvictOldestOutboundIncrTransferLocked();

        // ICCCM §2.7.2: subscribe PropertyChangeMask on the requestor BEFORE writing the INCR
        // size property so the initial PropertyDelete acknowledgment cannot be missed.
        EnsureOutboundIncrEventMaskLocked(requestor);

        if (!WriteSingleCard32Property(requestor, targetProperty, _incrAtom, new IntPtr(payload.Length)))
        {
            RestoreOutboundIncrEventMaskIfUnusedLocked(requestor);
            return false;
        }

        long now = Stopwatch.GetTimestamp();
        _activeOutboundIncrTransfers[key] = new OutboundIncrTransfer(
            requestor,
            targetProperty,
            propertyType,
            chunks,
            now);
        return true;
    }

    private void EnsureOutboundIncrEventMaskLocked(IntPtr requestor)
    {
        if (_outboundIncrWindowMasks.ContainsKey(requestor))
            return;

        try
        {
            if (X11Native.XGetWindowAttributes(_display, requestor, out X11Native.XWindowAttributes attrs) != 0)
            {
                long currentMask = attrs.your_event_mask.ToInt64();
                if ((currentMask & X11Native.PropertyChangeMask) == 0)
                {
                    XSelectInput(_display, requestor, new IntPtr(currentMask | X11Native.PropertyChangeMask));
                    _outboundIncrWindowMasks[requestor] = attrs.your_event_mask;
                }
            }
            else if (requestor != _window)
            {
                XSelectInput(_display, requestor, new IntPtr(X11Native.PropertyChangeMask));
                _outboundIncrWindowMasks[requestor] = IntPtr.Zero;
            }
        }
        catch
        {
            // Ignore X11 event mask errors on transient requestor windows.
        }
    }

    private void RestoreOutboundIncrEventMaskIfUnusedLocked(IntPtr requestor)
    {
        if (!_outboundIncrWindowMasks.TryGetValue(requestor, out IntPtr originalMask))
            return;

        foreach (OutboundIncrTransfer active in _activeOutboundIncrTransfers.Values)
        {
            if (active.Window == requestor)
                return;
        }

        _outboundIncrWindowMasks.Remove(requestor);
        if (!HasNativeDisplay)
            return;

        try
        {
            XSelectInput(_display, requestor, originalMask);
            X11Native.XFlush(_display);
        }
        catch
        {
            // Requestor window may already have been destroyed.
        }
    }

    private void RemoveOutboundIncrTransferLocked(OutboundIncrKey key)
    {
        if (!_activeOutboundIncrTransfers.TryGetValue(key, out OutboundIncrTransfer? transfer))
            return;

        _activeOutboundIncrTransfers.Remove(key);
        RestoreOutboundIncrEventMaskIfUnusedLocked(transfer.Window);
    }

    private void EvictStaleOutboundIncrTransfersLocked()
    {
        if (_activeOutboundIncrTransfers.Count == 0)
            return;

        long now = Stopwatch.GetTimestamp();
        List<OutboundIncrKey>? staleKeys = null;

        foreach (KeyValuePair<OutboundIncrKey, OutboundIncrTransfer> entry in _activeOutboundIncrTransfers)
        {
            if (ElapsedMillisecondsSince(entry.Value.LastActivityTimestamp, now) >= OutboundIncrTimeoutMs)
            {
                staleKeys ??= new List<OutboundIncrKey>(2);
                staleKeys.Add(entry.Key);
            }
        }

        if (staleKeys == null)
            return;

        for (int i = 0; i < staleKeys.Count; i++)
            RemoveOutboundIncrTransferLocked(staleKeys[i]);
    }

    private void EvictOldestOutboundIncrTransferLocked()
    {
        if (_activeOutboundIncrTransfers.Count == 0)
            return;

        bool found = false;
        OutboundIncrKey oldestKey = default;
        long oldestStarted = long.MaxValue;

        foreach (KeyValuePair<OutboundIncrKey, OutboundIncrTransfer> entry in _activeOutboundIncrTransfers)
        {
            if (!found || entry.Value.StartedTimestamp < oldestStarted)
            {
                found = true;
                oldestStarted = entry.Value.StartedTimestamp;
                oldestKey = entry.Key;
            }
        }

        if (found)
            RemoveOutboundIncrTransferLocked(oldestKey);
    }

    private void ClearAllOutboundIncrTransfersLocked()
    {
        if (_activeOutboundIncrTransfers.Count == 0 && _outboundIncrWindowMasks.Count == 0)
            return;

        _activeOutboundIncrTransfers.Clear();

        if (HasNativeDisplay && _outboundIncrWindowMasks.Count > 0)
        {
            foreach (KeyValuePair<IntPtr, IntPtr> entry in _outboundIncrWindowMasks)
            {
                try
                {
                    XSelectInput(_display, entry.Key, entry.Value);
                }
                catch
                {
                    // Requestor window may already have been destroyed.
                }
            }

            try
            {
                X11Native.XFlush(_display);
            }
            catch
            {
            }
        }

        _outboundIncrWindowMasks.Clear();
    }

    private List<IntPtr> CollectActiveIncrWindowsLocked()
    {
        var windows = new List<IntPtr>(_activeOutboundIncrTransfers.Count);
        foreach (OutboundIncrTransfer transfer in _activeOutboundIncrTransfers.Values)
        {
            if (!windows.Contains(transfer.Window))
                windows.Add(transfer.Window);
        }

        return windows;
    }

    private static double ElapsedMillisecondsSince(long startTimestamp, long currentTimestamp)
    {
        long delta = currentTimestamp - startTimestamp;
        if (delta <= 0)
            return 0d;

        return delta * 1000.0 / Stopwatch.Frequency;
    }

    private bool WriteBytesProperty(IntPtr requestor, IntPtr property, IntPtr typeAtom, byte[] payload)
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

    private string? RequestExternalTextLocked(IntPtr selectionAtom)
    {
        if (_utf8StringAtom != IntPtr.Zero)
        {
            byte[]? utf8 = RequestExternalSelectionBytesLocked(selectionAtom, _utf8StringAtom);
            if (utf8 != null)
                return Encoding.UTF8.GetString(utf8);
        }

        if (_textPlainUtf8Atom != IntPtr.Zero)
        {
            byte[]? plainUtf8 = RequestExternalSelectionBytesLocked(selectionAtom, _textPlainUtf8Atom);
            if (plainUtf8 != null)
                return Encoding.UTF8.GetString(plainUtf8);
        }

        if (_textPlainAtom != IntPtr.Zero)
        {
            byte[]? plain = RequestExternalSelectionBytesLocked(selectionAtom, _textPlainAtom);
            if (plain != null)
                return Encoding.UTF8.GetString(plain);
        }

        if (_stringAtom != IntPtr.Zero)
        {
            byte[]? latin1 = RequestExternalSelectionBytesLocked(selectionAtom, _stringAtom);
            if (latin1 != null)
                return DecodeLatin1(latin1, 0, latin1.Length);
        }

        return null;
    }

    private string? RequestExternalRtfLocked()
    {
        if (_textRtfAtom != IntPtr.Zero)
        {
            byte[]? rtfBytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _textRtfAtom);
            if (rtfBytes != null)
                return DecodeRtfPayload(rtfBytes);
        }

        if (_applicationRtfAtom != IntPtr.Zero)
        {
            byte[]? appRtfBytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _applicationRtfAtom);
            if (appRtfBytes != null)
                return DecodeRtfPayload(appRtfBytes);
        }

        return null;
    }

    private IReadOnlyList<string>? RequestExternalFilesLocked()
    {
        if (_textUriListAtom != IntPtr.Zero)
        {
            byte[]? uriBytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _textUriListAtom);
            if (uriBytes != null && uriBytes.Length > 0)
            {
                string uriList = Encoding.UTF8.GetString(uriBytes);
                IReadOnlyList<string> decoded = LinuxFileDialogProvider.DecodeFileUriList(uriList);
                if (decoded.Count > 0)
                    return decoded;
            }
        }

        if (_gnomeCopiedFilesAtom != IntPtr.Zero)
        {
            byte[]? gnomeBytes = RequestExternalSelectionBytesLocked(_clipboardAtom, _gnomeCopiedFilesAtom);
            if (gnomeBytes != null && gnomeBytes.Length > 0)
            {
                string raw = Encoding.UTF8.GetString(gnomeBytes);
                int firstNewline = raw.IndexOf('\n');
                string uriSection = firstNewline >= 0 ? raw.Substring(firstNewline + 1) : raw;
                IReadOnlyList<string> decoded = LinuxFileDialogProvider.DecodeFileUriList(uriSection);
                if (decoded.Count > 0)
                    return decoded;
            }
        }

        return null;
    }

    private HashSet<IntPtr>? RequestExternalTargetsLocked(IntPtr selectionAtom)
    {
        if (selectionAtom == IntPtr.Zero || _targetsAtom == IntPtr.Zero || _transferPropertyAtom == IntPtr.Zero)
            return null;

        IntPtr? prop = WaitForSelectionNotifyPropertyLocked(selectionAtom, _targetsAtom);
        if (!prop.HasValue || prop.Value == IntPtr.Zero)
            return null;

        IntPtr property = prop.Value;
        IntPtr propData = IntPtr.Zero;
        try
        {
            int status = X11Native.XGetWindowProperty(
                _display,
                _window,
                property,
                IntPtr.Zero,
                new IntPtr(4096),
                false,
                IntPtr.Zero,
                out IntPtr actualType,
                out int actualFormat,
                out IntPtr nitems,
                out _,
                out propData);

            if (status != 0 || actualType == IntPtr.Zero || actualFormat != 32 || propData == IntPtr.Zero)
                return null;

            long countLong = nitems.ToInt64();
            if (countLong <= 0 || countLong > 4096)
                return null;

            int count = (int)countLong;
            IntPtr[] atoms = new IntPtr[count];
            Marshal.Copy(propData, atoms, 0, count);

            var set = new HashSet<IntPtr>();
            for (int i = 0; i < count; i++)
                set.Add(atoms[i]);
            return set;
        }
        finally
        {
            if (propData != IntPtr.Zero)
                X11Native.XFree(propData);

            X11Native.XDeleteProperty(_display, _window, property);
            X11Native.XFlush(_display);
        }
    }

    private byte[]? RequestExternalSelectionBytesLocked(IntPtr selectionAtom, IntPtr targetAtom)
    {
        if (selectionAtom == IntPtr.Zero || targetAtom == IntPtr.Zero || _transferPropertyAtom == IntPtr.Zero)
            return null;

        IntPtr? prop = WaitForSelectionNotifyPropertyLocked(selectionAtom, targetAtom);
        if (!prop.HasValue || prop.Value == IntPtr.Zero)
            return null;

        return ReadSelectionPropertyBytesLocked(prop.Value);
    }

    private IntPtr? WaitForSelectionNotifyPropertyLocked(IntPtr selectionAtom, IntPtr targetAtom)
    {
        X11Native.XDeleteProperty(_display, _window, _transferPropertyAtom);
        X11Native.XConvertSelection(
            _display,
            selectionAtom,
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
                    if (ev.SelectionEvent.time != IntPtr.Zero)
                        _lastEventTimestamp = ev.SelectionEvent.time;

                    if (ev.SelectionEvent.selection == selectionAtom)
                        return ev.SelectionEvent.property;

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

    private byte[]? ReadSelectionPropertyBytesLocked(IntPtr property)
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

            return ReadIncrSelectionPropertyBytesLocked(property);
        }

        try
        {
            if (actualType == IntPtr.Zero || actualFormat != 8)
                return null;

            long initialCount = nitems.ToInt64();
            long remainingBytes = bytesAfter.ToInt64();

            if (initialCount <= 0 && remainingBytes <= 0)
                return Array.Empty<byte>();

            if (remainingBytes <= 0)
            {
                if (propData == IntPtr.Zero || initialCount > MaxTransferBytes)
                    return null;

                int byteLength = (int)initialCount;
                byte[] buffer = new byte[byteLength];
                Marshal.Copy(propData, buffer, 0, byteLength);
                return buffer;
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

            return stream.ToArray();
        }
        finally
        {
            if (propData != IntPtr.Zero)
                X11Native.XFree(propData);

            X11Native.XDeleteProperty(_display, _window, property);
            X11Native.XFlush(_display);
        }
    }

    private byte[]? ReadIncrSelectionPropertyBytesLocked(IntPtr property)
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
                while (X11Native.XCheckTypedWindowEvent(_display, _window, X11Native.PropertyNotify, out X11Native.XEvent ev))
                {
                    X11Native.XPropertyEvent propEv = ev.PropertyEvent;
                    if (propEv.time != IntPtr.Zero)
                        _lastEventTimestamp = propEv.time;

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
                        return accumulated.ToArray();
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

    private static bool ContainsAnyTarget(HashSet<IntPtr> targets, params IntPtr[] candidates)
    {
        for (int i = 0; i < candidates.Length; i++)
        {
            IntPtr atom = candidates[i];
            if (atom != IntPtr.Zero && targets.Contains(atom))
                return true;
        }
        return false;
    }

    private static string DecodeHtmlPayload(byte[] bytes)
    {
        if (bytes.Length == 0)
            return string.Empty;

        // Handle UTF-16LE / UTF-16BE BOMs emitted by some browsers (e.g. Firefox/Chromium) for text/html.
        if (bytes.Length >= 2)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2).TrimEnd('\0');
            if (bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2).TrimEnd('\0');
        }

        // Strip UTF-8 BOM if present.
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).TrimEnd('\0');

        return Encoding.UTF8.GetString(bytes).TrimEnd('\0');
    }

    private static string DecodeRtfPayload(byte[] bytes)
    {
        if (bytes.Length == 0)
            return string.Empty;

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).TrimEnd('\0');

        return Encoding.UTF8.GetString(bytes).TrimEnd('\0');
    }

    private static byte[] CloneBytes(byte[] source)
    {
        byte[] copy = new byte[source.Length];
        if (source.Length > 0)
            Buffer.BlockCopy(source, 0, copy, 0, source.Length);
        return copy;
    }

    private static bool HasPngSignature(byte[] bytes)
    {
        if (bytes.Length < PngSignature.Length)
            return false;

        for (int i = 0; i < PngSignature.Length; i++)
        {
            if (bytes[i] != PngSignature[i])
                return false;
        }
        return true;
    }

    private static bool IsUnreservedUriPathByte(byte b)
    {
        return (b >= (byte)'A' && b <= (byte)'Z') ||
               (b >= (byte)'a' && b <= (byte)'z') ||
               (b >= (byte)'0' && b <= (byte)'9') ||
               b == (byte)'/' ||
               b == (byte)'-' ||
               b == (byte)'_' ||
               b == (byte)'.' ||
               b == (byte)'~' ||
               b == (byte)':';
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
