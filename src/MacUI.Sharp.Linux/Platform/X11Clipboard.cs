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
/// Native Linux X11 ICCCM <c>CLIPBOARD</c> implementation supporting <see cref="IRichClipboard"/>
/// (plain text, HTML <c>text/html</c>, PNG images <c>image/png</c>, and file lists <c>text/uri-list</c> /
/// <c>x-special/gnome-copied-files</c>), asserting X11 <c>CLIPBOARD</c> selection ownership via
/// <see cref="X11Native.XSetSelectionOwner"/>, responding to <c>SelectionRequest</c> (<c>TARGETS</c> and
/// all stored MIME types), reading large external selections via ICCCM <c>INCR</c> chunked transfers while
/// preserving unrelated Xdnd/property events via <c>XPutBackEvent</c>, and gracefully falling back to
/// thread-safe in-memory storage when disconnected (<see cref="IntPtr.Zero"/>) or running on a non-Linux host.
/// </summary>
public sealed class X11Clipboard : IRichClipboard
{
    private const int ExternalSelectionTimeoutMs = 150;
    private const int ExternalSelectionPollDelayMs = 2;
    private const int IncrChunkTimeoutMs = 1000;
    private const int IncrTotalTimeoutMs = 5000;
    private const int MaxTransferBytes = 16 * 1024 * 1024;
    private const int PropertyReadWords = 1024 * 1024; // 4 MiB in 32-bit units
    private const int PropertyNotify = 28;
    private const int PropertyNewValue = 0;

    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly object s_processOwnerSync = new();
    private static IntPtr s_processOwnerWindow;
    private static MacDataObject? s_processOwnerData;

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
    private IntPtr _textPlainUtf8Atom;
    private IntPtr _textPlainAtom;
    private IntPtr _stringAtom;
    private IntPtr _textAtom;
    private IntPtr _textHtmlAtom;
    private IntPtr _imagePngAtom;
    private IntPtr _textUriListAtom;
    private IntPtr _gnomeCopiedFilesAtom;
    private IntPtr _incrAtom;
    private IntPtr _transferPropertyAtom;
    private byte[]? _cachedPngBytes;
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

                // Same-process multi-window short-circuit: avoid XConvertSelection UI-thread deadlock.
                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return inProcessData?.Text;

                return RequestExternalTextLocked();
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

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked();
                if (targets != null)
                {
                    return ContainsAnyTarget(targets, _utf8StringAtom, _textPlainUtf8Atom, _textPlainAtom, _stringAtom, _textAtom);
                }

                return !string.IsNullOrEmpty(RequestExternalTextLocked());
            }
            catch
            {
                return false;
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

                byte[]? bytes = RequestExternalSelectionBytesLocked(_textHtmlAtom);
                return bytes != null ? DecodeHtmlPayload(bytes) : null;
            }
            catch
            {
                return null;
            }
        }
    }

    /// <inheritdoc />
    public void SetHtml(string html, string? plainTextFallback = null)
    {
        lock (_sync)
        {
            _local.SetHtml(html ?? string.Empty, plainTextFallback);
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

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked();
                if (targets != null)
                    return targets.Contains(_textHtmlAtom);

                byte[]? htmlBytes = RequestExternalSelectionBytesLocked(_textHtmlAtom);
                return htmlBytes != null && htmlBytes.Length > 0;
            }
            catch
            {
                return false;
            }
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

                byte[]? pngBytes = RequestExternalSelectionBytesLocked(_imagePngAtom);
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
                return _local.ContainsImage();

            try
            {
                EnsureAtomsInitialized();
                if (_clipboardAtom == IntPtr.Zero || _imagePngAtom == IntPtr.Zero)
                    return false;

                IntPtr owner = X11Native.XGetSelectionOwner(_display, _clipboardAtom);
                if (owner == _window)
                {
                    _ownsSelection = true;
                    return _local.ContainsImage();
                }

                _ownsSelection = false;
                if (owner == IntPtr.Zero)
                    return false;

                if (TryGetProcessOwnedData(owner, out MacDataObject? inProcessData))
                    return inProcessData?.Image != null;

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked();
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

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked();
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

                HashSet<IntPtr>? targets = RequestExternalTargetsLocked();
                var data = new MacDataObject();

                if (targets == null || ContainsAnyTarget(targets, _textUriListAtom, _gnomeCopiedFilesAtom))
                {
                    IReadOnlyList<string>? files = RequestExternalFilesLocked();
                    if (files != null && files.Count > 0)
                        data.Files = files;
                }

                if (targets != null && targets.Contains(_imagePngAtom))
                {
                    byte[]? pngBytes = RequestExternalSelectionBytesLocked(_imagePngAtom);
                    MacImageSource? img = DecodeImageFromPng(pngBytes);
                    if (img != null)
                        data.Image = img;
                }

                if (targets != null && targets.Contains(_textHtmlAtom))
                {
                    byte[]? htmlBytes = RequestExternalSelectionBytesLocked(_textHtmlAtom);
                    if (htmlBytes != null)
                        data.Html = DecodeHtmlPayload(htmlBytes);
                }

                if (targets == null || ContainsAnyTarget(targets, _utf8StringAtom, _textPlainUtf8Atom, _textPlainAtom, _stringAtom, _textAtom))
                {
                    string? text = RequestExternalTextLocked();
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

        byte[]? encodedPng = data.Image != null ? EncodeImageToPng(data.Image) : null;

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
    /// Processes an incoming X11 <c>SelectionRequest</c> event for <c>TARGETS</c>, <c>UTF8_STRING</c>,
    /// <c>text/plain</c>, <c>STRING</c>, <c>TEXT</c>, <c>text/html</c>, <c>image/png</c>,
    /// <c>text/uri-list</c>, or <c>x-special/gnome-copied-files</c> and sends the corresponding ICCCM
    /// <c>SelectionNotify</c> reply.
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
                        if (WriteSupportedTargetsLocked(request.requestor, targetProperty))
                            notify.SelectionEvent.property = targetProperty;
                    }
                    else if (request.target == _utf8StringAtom ||
                             request.target == _textPlainUtf8Atom ||
                             request.target == _textPlainAtom ||
                             request.target == _stringAtom ||
                             request.target == _textAtom)
                    {
                        string? text = _local.GetText();
                        if (text != null)
                        {
                            bool useLatin1 = request.target == _stringAtom;
                            byte[] payload = useLatin1 ? EncodeLatin1(text) : Encoding.UTF8.GetBytes(text);
                            IntPtr propertyType = request.target == _textAtom
                                ? (_utf8StringAtom != IntPtr.Zero ? _utf8StringAtom : _stringAtom)
                                : request.target;

                            if (WriteBytesProperty(request.requestor, targetProperty, propertyType, payload))
                                notify.SelectionEvent.property = targetProperty;
                        }
                    }
                    else if (_textHtmlAtom != IntPtr.Zero && request.target == _textHtmlAtom)
                    {
                        string? html = _local.GetHtml();
                        if (html != null)
                        {
                            byte[] payload = Encoding.UTF8.GetBytes(html);
                            if (WriteBytesProperty(request.requestor, targetProperty, _textHtmlAtom, payload))
                                notify.SelectionEvent.property = targetProperty;
                        }
                    }
                    else if (_imagePngAtom != IntPtr.Zero && request.target == _imagePngAtom)
                    {
                        byte[]? pngBytes = EnsureCachedPngBytesLocked();
                        if (pngBytes != null && pngBytes.Length > 0 &&
                            WriteBytesProperty(request.requestor, targetProperty, _imagePngAtom, pngBytes))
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
                            if (WriteBytesProperty(request.requestor, targetProperty, _textUriListAtom, payload))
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
                            if (WriteBytesProperty(request.requestor, targetProperty, _gnomeCopiedFilesAtom, payload))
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
            {
                _ownsSelection = false;
                ClearProcessOwnerIfMatches(_window);
            }
        }
    }

    internal void ReleaseSelectionIfOwned()
    {
        lock (_sync)
        {
            ClearProcessOwnerIfMatches(_window);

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

    private void AssertSelectionOwnershipLocked()
    {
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
            if (_ownsSelection)
                RegisterProcessOwner(_window, _local.GetDataObject());
            else
                ClearProcessOwnerIfMatches(_window);
        }
        catch
        {
            _ownsSelection = false;
            ClearProcessOwnerIfMatches(_window);
        }
    }

    private void EnsureAtomsInitialized()
    {
        if (_atomsInitialized || !IsConnected)
            return;

        _clipboardAtom = X11Native.XInternAtom(_display, "CLIPBOARD", false);
        _targetsAtom = X11Native.XInternAtom(_display, "TARGETS", false);
        _utf8StringAtom = X11Native.XInternAtom(_display, "UTF8_STRING", false);
        _textPlainUtf8Atom = X11Native.XInternAtom(_display, "text/plain;charset=utf-8", false);
        _textPlainAtom = X11Native.XInternAtom(_display, "text/plain", false);
        _stringAtom = new IntPtr(X11Native.XA_STRING);
        _textAtom = X11Native.XInternAtom(_display, "TEXT", false);
        _textHtmlAtom = X11Native.XInternAtom(_display, "text/html", false);
        _imagePngAtom = X11Native.XInternAtom(_display, "image/png", false);
        _textUriListAtom = X11Native.XInternAtom(_display, "text/uri-list", false);
        _gnomeCopiedFilesAtom = X11Native.XInternAtom(_display, "x-special/gnome-copied-files", false);
        _incrAtom = X11Native.XInternAtom(_display, "INCR", false);
        _transferPropertyAtom = X11Native.XInternAtom(_display, "MACUI_CLIPBOARD_DATA", false);
        _atomsInitialized = true;
    }

    private byte[]? EnsureCachedPngBytesLocked()
    {
        if (_cachedPngBytes != null)
            return _cachedPngBytes;

        MacImageSource? img = _local.GetImage();
        if (img == null)
            return null;

        _cachedPngBytes = EncodeImageToPng(img);
        return _cachedPngBytes;
    }

    private bool WriteSupportedTargetsLocked(IntPtr requestor, IntPtr property)
    {
        var targets = new List<IntPtr>(10);
        void AddIfNonZero(IntPtr atom)
        {
            if (atom != IntPtr.Zero && !targets.Contains(atom))
                targets.Add(atom);
        }

        AddIfNonZero(_targetsAtom);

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

        if (_local.ContainsImage() && EnsureCachedPngBytesLocked() != null)
            AddIfNonZero(_imagePngAtom);

        if (_local.ContainsFiles())
        {
            AddIfNonZero(_textUriListAtom);
            AddIfNonZero(_gnomeCopiedFilesAtom);
        }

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

    private string? RequestExternalTextLocked()
    {
        if (_utf8StringAtom != IntPtr.Zero)
        {
            byte[]? utf8 = RequestExternalSelectionBytesLocked(_utf8StringAtom);
            if (utf8 != null)
                return Encoding.UTF8.GetString(utf8);
        }

        if (_textPlainUtf8Atom != IntPtr.Zero)
        {
            byte[]? plainUtf8 = RequestExternalSelectionBytesLocked(_textPlainUtf8Atom);
            if (plainUtf8 != null)
                return Encoding.UTF8.GetString(plainUtf8);
        }

        if (_textPlainAtom != IntPtr.Zero)
        {
            byte[]? plain = RequestExternalSelectionBytesLocked(_textPlainAtom);
            if (plain != null)
                return Encoding.UTF8.GetString(plain);
        }

        if (_stringAtom != IntPtr.Zero)
        {
            byte[]? latin1 = RequestExternalSelectionBytesLocked(_stringAtom);
            if (latin1 != null)
                return DecodeLatin1(latin1, 0, latin1.Length);
        }

        return null;
    }

    private IReadOnlyList<string>? RequestExternalFilesLocked()
    {
        if (_textUriListAtom != IntPtr.Zero)
        {
            byte[]? uriBytes = RequestExternalSelectionBytesLocked(_textUriListAtom);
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
            byte[]? gnomeBytes = RequestExternalSelectionBytesLocked(_gnomeCopiedFilesAtom);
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

    private HashSet<IntPtr>? RequestExternalTargetsLocked()
    {
        if (_targetsAtom == IntPtr.Zero || _transferPropertyAtom == IntPtr.Zero)
            return null;

        IntPtr? prop = WaitForSelectionNotifyPropertyLocked(_targetsAtom);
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

    private byte[]? RequestExternalSelectionBytesLocked(IntPtr targetAtom)
    {
        if (targetAtom == IntPtr.Zero || _transferPropertyAtom == IntPtr.Zero)
            return null;

        IntPtr? prop = WaitForSelectionNotifyPropertyLocked(targetAtom);
        if (!prop.HasValue || prop.Value == IntPtr.Zero)
            return null;

        return ReadSelectionPropertyBytesLocked(prop.Value);
    }

    private IntPtr? WaitForSelectionNotifyPropertyLocked(IntPtr targetAtom)
    {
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
