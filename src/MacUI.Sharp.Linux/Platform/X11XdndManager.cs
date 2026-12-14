using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Native Linux X11 Xdnd v5 drag-and-drop protocol manager providing pure cross-platform Xdnd
/// protocol codecs/helpers (working identically on Windows and Linux for unit testing), rich inbound
/// Xdnd multi-format &amp; ICCCM <c>INCR</c> transfer support (<c>text/uri-list</c>, UTF-8 text,
/// <c>text/html</c>, <c>image/png</c>, <c>text/rtf</c>), recursive <c>XdndAware</c>/<c>XdndProxy</c>
/// target discovery, and a full outbound Xdnd v5 source drag loop (<see cref="StartOutboundDrag"/>).
/// Compatible with .NET Framework 4.8 and .NET 8-11 (including NativeAOT).
/// </summary>
public sealed class X11XdndManager
{
    /// <summary>Supported Xdnd protocol version advertised in <c>XdndAware</c> and <c>XdndEnter</c>.</summary>
    public const int XdndProtocolVersion = 5;

    /// <summary>Minimum supported peer Xdnd protocol version.</summary>
    public const int MinSupportedXdndVersion = 3;

    /// <summary>Payload threshold (256 KiB) above which outbound <c>SelectionRequest</c> replies switch to ICCCM <c>INCR</c>.</summary>
    public const int IncrThresholdBytes = 256 * 1024;

    /// <summary>Maximum byte size of each outbound ICCCM <c>INCR</c> chunk (128 KiB, safely below core X11 request limits).</summary>
    public const int IncrChunkSizeBytes = 128 * 1024;

    /// <summary>Default maximum allowed byte size (16 MiB) when assembling inbound <c>INCR</c> chunks.</summary>
    public const int DefaultMaxIncrBytes = 16 * 1024 * 1024;

    /// <summary>MIME type for RFC 2483 / RFC 8089 file URI lists.</summary>
    public const string MimeUriList = "text/uri-list";

    /// <summary>MIME type for UTF-8 plain text.</summary>
    public const string MimeTextPlainUtf8 = "text/plain;charset=utf-8";

    /// <summary>X11 ICCCM UTF-8 string target atom name.</summary>
    public const string MimeUtf8String = "UTF8_STRING";

    /// <summary>MIME type for generic plain text.</summary>
    public const string MimeTextPlain = "text/plain";

    /// <summary>X11 ICCCM ISO-8859-1 <c>STRING</c> target atom name.</summary>
    public const string MimeString = "STRING";

    /// <summary>MIME type for HTML markup payloads.</summary>
    public const string MimeTextHtml = "text/html";

    /// <summary>MIME type for lossless PNG image payloads.</summary>
    public const string MimeImagePng = "image/png";

    /// <summary>Primary MIME type for Rich Text Format payloads.</summary>
    public const string MimeTextRtf = "text/rtf";

    /// <summary>Alternate MIME type for Rich Text Format payloads.</summary>
    public const string MimeApplicationRtf = "application/rtf";

    private const int GrabModeAsync = 1;
    private const int GrabSuccess = 0;
    private const int IsViewable = 2;
    private const int InputOnly = 2;
    private const int PropertyNewValue = 0;
    private const int PropertyDelete = 1;
    private const int XA_WINDOW = 33;

    private const int MaxWindowTreeDepth = 32;
    private const int MaxTypeListAtoms = 1024;
    private const int PropertyReadWords = 1024 * 1024; // 4 MiB in 32-bit units
    private const int FinishWaitTimeoutMs = 1500;
    private const int FinishHardMaxTimeoutMs = 5000;
    private const int PendingStatusGraceTimeoutMs = 150;
    private const int PositionAckSafetyTimeoutMs = 100;
    private const int InboundSelectionNotifyTimeoutMs = 500;
    private const int DefaultIncrChunkTimeoutMs = 1000;
    private const int DefaultIncrTotalTimeoutMs = 5000;
    private const int EventPollWaitMs = 8;
    private const int EventSleepFallbackMs = 4;

    [DllImport(X11Native.LibX11, EntryPoint = "XGrabPointer")]
    private static extern int XGrabPointer(
        IntPtr display,
        IntPtr grabWindow,
        [MarshalAs(UnmanagedType.Bool)] bool ownerEvents,
        uint eventMask,
        int pointerMode,
        int keyboardMode,
        IntPtr confineTo,
        IntPtr cursor,
        IntPtr time);

    [DllImport(X11Native.LibX11, EntryPoint = "XGrabKeyboard")]
    private static extern int XGrabKeyboard(
        IntPtr display,
        IntPtr grabWindow,
        [MarshalAs(UnmanagedType.Bool)] bool ownerEvents,
        int pointerMode,
        int keyboardMode,
        IntPtr time);

    [DllImport(X11Native.LibX11, EntryPoint = "XUngrabKeyboard")]
    private static extern int XUngrabKeyboard(IntPtr display, IntPtr time);

    [DllImport(X11Native.LibX11, EntryPoint = "XQueryTree")]
    private static extern int XQueryTree(
        IntPtr display,
        IntPtr window,
        out IntPtr rootReturn,
        out IntPtr parentReturn,
        out IntPtr childrenReturn,
        out uint nchildrenReturn);

    [DllImport(X11Native.LibX11, EntryPoint = "XPutBackEvent")]
    private static extern int XPutBackEvent(IntPtr display, ref X11Native.XEvent ev);

    [DllImport(X11Native.LibX11, EntryPoint = "XSelectInput")]
    private static extern int XSelectInput(IntPtr display, IntPtr window, IntPtr eventMask);

    [DllImport(X11Native.LibX11, EntryPoint = "XCheckTypedEvent")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool XCheckTypedEvent(IntPtr display, int eventType, out X11Native.XEvent eventReturn);

    private sealed class XdndAtoms
    {
        public IntPtr XdndAware;
        public IntPtr XdndProxy;
        public IntPtr XdndEnter;
        public IntPtr XdndPosition;
        public IntPtr XdndStatus;
        public IntPtr XdndLeave;
        public IntPtr XdndDrop;
        public IntPtr XdndFinished;
        public IntPtr XdndSelection;
        public IntPtr XdndTypeList;
        public IntPtr XdndActionCopy;
        public IntPtr XdndActionMove;
        public IntPtr XdndActionLink;
        public IntPtr Targets;
        public IntPtr Incr;
        public IntPtr TransferProperty;
        public IntPtr TextUriList;
        public IntPtr TextPlainUtf8;
        public IntPtr Utf8String;
        public IntPtr TextPlain;
        public IntPtr StringAtom;
        public IntPtr TextHtml;
        public IntPtr ImagePng;
        public IntPtr TextRtf;
        public IntPtr ApplicationRtf;
    }

    private sealed class OutboundIncrTransfer
    {
        public OutboundIncrTransfer(
            IntPtr requestor,
            IntPtr property,
            IntPtr typeAtom,
            byte[] payload,
            IntPtr previousEventMask,
            bool modifiedEventMask)
        {
            Requestor = requestor;
            Property = property;
            TypeAtom = typeAtom;
            Payload = payload;
            PreviousEventMask = previousEventMask;
            ModifiedEventMask = modifiedEventMask;
        }

        public IntPtr Requestor { get; }
        public IntPtr Property { get; }
        public IntPtr TypeAtom { get; }
        public byte[] Payload { get; }
        public IntPtr PreviousEventMask { get; }
        public bool ModifiedEventMask { get; }
        public int Offset { get; set; }
        public bool TerminatorSent { get; set; }
        public bool Completed { get; set; }
    }

    private readonly object _atomLock = new();
    private IntPtr _cachedAtomDisplay;
    private XdndAtoms? _cachedAtoms;

    /// <summary>
    /// Initializes a new <see cref="X11XdndManager"/> instance.
    /// </summary>
    public X11XdndManager()
    {
    }

    // =========================================================================
    // 1. Pure Testable Xdnd Protocol Helpers (Cross-Platform Windows & Linux)
    // =========================================================================

    /// <summary>
    /// Parses the offered MIME type atoms from an <c>XdndEnter</c> client message.
    /// When bit 0 of <paramref name="data1Flags"/> is set, reads the full atom list via
    /// <paramref name="typeListPropertyReader"/> (falling back to inline <paramref name="data2"/>–<paramref name="data4"/>
    /// if the reader is omitted or returns no valid atoms); otherwise extracts up to three inline
    /// non-zero atoms from <paramref name="data2"/>, <paramref name="data3"/>, and <paramref name="data4"/>.
    /// Deduplicates atoms while preserving source-advertised priority order.
    /// </summary>
    public static IReadOnlyList<IntPtr> ParseXdndEnterTypes(
        long data1Flags,
        IntPtr data2,
        IntPtr data3,
        IntPtr data4,
        Func<IntPtr[]>? typeListPropertyReader = null)
    {
        bool hasMoreThanThreeTypes = (data1Flags & 1L) != 0;

        if (hasMoreThanThreeTypes && typeListPropertyReader != null)
        {
            IntPtr[]? propertyAtoms = typeListPropertyReader();
            if (propertyAtoms != null && propertyAtoms.Length > 0)
            {
                var result = new List<IntPtr>(propertyAtoms.Length);
                for (int i = 0; i < propertyAtoms.Length; i++)
                {
                    IntPtr atom = propertyAtoms[i];
                    if (atom != IntPtr.Zero && !result.Contains(atom))
                        result.Add(atom);
                }

                if (result.Count > 0)
                    return result;
            }
        }

        var inlineTypes = new List<IntPtr>(3);
        if (data2 != IntPtr.Zero)
            inlineTypes.Add(data2);
        if (data3 != IntPtr.Zero && !inlineTypes.Contains(data3))
            inlineTypes.Add(data3);
        if (data4 != IntPtr.Zero && !inlineTypes.Contains(data4))
            inlineTypes.Add(data4);

        return inlineTypes.Count == 0 ? Array.Empty<IntPtr>() : inlineTypes;
    }

    /// <summary>
    /// Extracts the Xdnd protocol version from bits 24–31 of <c>XdndEnter.data.l[1]</c>.
    /// </summary>
    public static int ExtractXdndEnterVersion(long data1Flags) =>
        (int)((data1Flags >> 24) & 0xFFL);

    /// <summary>
    /// Maps an Xdnd action atom (<c>XdndActionCopy</c>, <c>XdndActionMove</c>, or <c>XdndActionLink</c>)
    /// to a preferred <see cref="MacDragDropEffects"/> constrained by <paramref name="allowedEffects"/>.
    /// Returns the directly matched action when permitted; otherwise falls back to the highest-priority
    /// permitted effect (<see cref="MacDragDropEffects.Copy"/>, then <see cref="MacDragDropEffects.Move"/>,
    /// then <see cref="MacDragDropEffects.Link"/>), or <see cref="MacDragDropEffects.None"/> when no effect is allowed.
    /// </summary>
    public static MacDragDropEffects SelectPreferredXdndAction(
        IntPtr requestedAction,
        IntPtr atomCopy,
        IntPtr atomMove,
        IntPtr atomLink,
        MacDragDropEffects allowedEffects)
    {
        MacDragDropEffects maskedAllowed = allowedEffects & MacDragDropEffects.All;
        if (maskedAllowed == MacDragDropEffects.None)
            return MacDragDropEffects.None;

        if (requestedAction != IntPtr.Zero)
        {
            if (atomCopy != IntPtr.Zero &&
                requestedAction == atomCopy &&
                (maskedAllowed & MacDragDropEffects.Copy) != 0)
            {
                return MacDragDropEffects.Copy;
            }

            if (atomMove != IntPtr.Zero &&
                requestedAction == atomMove &&
                (maskedAllowed & MacDragDropEffects.Move) != 0)
            {
                return MacDragDropEffects.Move;
            }

            if (atomLink != IntPtr.Zero &&
                requestedAction == atomLink &&
                (maskedAllowed & MacDragDropEffects.Link) != 0)
            {
                return MacDragDropEffects.Link;
            }
        }

        if ((maskedAllowed & MacDragDropEffects.Copy) != 0)
            return MacDragDropEffects.Copy;
        if ((maskedAllowed & MacDragDropEffects.Move) != 0)
            return MacDragDropEffects.Move;
        if ((maskedAllowed & MacDragDropEffects.Link) != 0)
            return MacDragDropEffects.Link;

        return MacDragDropEffects.None;
    }

    /// <summary>
    /// Packs X11 root coordinates (<paramref name="rootX"/>, <paramref name="rootY"/>) into the
    /// Xdnd v5 <c>XdndPosition.data.l[2]</c> format: <c>((rootX &amp; 0xFFFF) &lt;&lt; 16) | (rootY &amp; 0xFFFF)</c>.
    /// </summary>
    public static long PackXdndPositionXY(int rootX, int rootY)
    {
        long hi = ((long)rootX & 0xFFFFL) << 16;
        long lo = (long)rootY & 0xFFFFL;
        return hi | lo;
    }

    /// <summary>
    /// Unpacks X11 root coordinates from an Xdnd v5 <c>XdndPosition.data.l[2]</c> packed value,
    /// preserving signed 16-bit X11 wire coordinate semantics.
    /// </summary>
    public static (int RootX, int RootY) UnpackXdndPositionXY(long packed)
    {
        int rootX = (short)((packed >> 16) & 0xFFFFL);
        int rootY = (short)(packed & 0xFFFFL);
        return (rootX, rootY);
    }

    /// <summary>
    /// Validates the cumulative size cap against <paramref name="maxBytes"/> and concatenates
    /// ICCCM <c>INCR</c> byte chunks cleanly into a single contiguous byte array.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="maxBytes"/> is negative.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the combined chunk length exceeds <paramref name="maxBytes"/>.</exception>
    public static byte[] AssembleIncrChunks(IReadOnlyList<byte[]> chunks, int maxBytes = DefaultMaxIncrBytes)
    {
        if (maxBytes < 0)
            throw new ArgumentOutOfRangeException(nameof(maxBytes), maxBytes, "Maximum byte cap cannot be negative.");

        if (chunks == null || chunks.Count == 0)
            return Array.Empty<byte>();

        long totalLength = 0;
        for (int i = 0; i < chunks.Count; i++)
        {
            byte[]? chunk = chunks[i];
            if (chunk == null || chunk.Length == 0)
                continue;

            totalLength += chunk.Length;
            if (totalLength > maxBytes)
            {
                throw new InvalidOperationException(
                    $"Xdnd INCR transfer exceeded the maximum allowed size of {maxBytes} bytes.");
            }
        }

        if (totalLength == 0)
            return Array.Empty<byte>();

        byte[] assembled = new byte[(int)totalLength];
        int offset = 0;
        for (int i = 0; i < chunks.Count; i++)
        {
            byte[]? chunk = chunks[i];
            if (chunk == null || chunk.Length == 0)
                continue;

            Buffer.BlockCopy(chunk, 0, assembled, offset, chunk.Length);
            offset += chunk.Length;
        }

        return assembled;
    }

    /// <summary>
    /// Parses an RFC 2483 / RFC 8089 <c>text/uri-list</c> payload into deduplicated local filesystem paths
    /// with full UTF-8 percent-decoding, ignoring empty lines, <c>#</c> comments, and non-local URIs.
    /// </summary>
    public static IReadOnlyList<string> ParseXdndUriList(string? rawUriList) =>
        WaylandProtocolExtensions.ParseUriListToLocalPaths(rawUriList);

    /// <summary>
    /// Formats local file paths into an RFC 2483 / RFC 8089 <c>text/uri-list</c> payload.
    /// </summary>
    public static string EncodeXdndUriList(IReadOnlyList<string>? paths) =>
        X11Clipboard.EncodeFileUriList(paths);

    /// <summary>
    /// Returns <see langword="true"/> when a payload exceeds <paramref name="thresholdBytes"/>
    /// (256 KiB by default) and should be transferred via ICCCM <c>INCR</c>.
    /// </summary>
    public static bool ShouldUseIncrTransfer(int payloadByteCount, int thresholdBytes = IncrThresholdBytes) =>
        payloadByteCount > thresholdBytes;

    /// <summary>
    /// Builds the ordered list of Xdnd MIME type names to advertise for <paramref name="dataObject"/>.
    /// </summary>
    public static IReadOnlyList<string> BuildOutboundMimeOfferList(MacDataObject? dataObject)
    {
        if (dataObject == null || dataObject.IsEmpty)
            return Array.Empty<string>();

        var offered = new List<string>(8);
        bool hasFiles = dataObject.Files != null && dataObject.Files.Count > 0;
        bool hasImage = HasEncodableImagePayload(dataObject);
        bool hasHtml = dataObject.Html != null;
        bool hasRtf = dataObject.Rtf != null;
        bool hasText = dataObject.Text != null || hasFiles;

        if (hasFiles)
            offered.Add(MimeUriList);
        if (hasImage)
            offered.Add(MimeImagePng);
        if (hasHtml)
            offered.Add(MimeTextHtml);
        if (hasRtf)
            offered.Add(MimeTextRtf);

        if (hasText)
        {
            offered.Add(MimeTextPlainUtf8);
            offered.Add(MimeUtf8String);
            offered.Add(MimeTextPlain);
            offered.Add(MimeString);
        }

        return offered.Count == 0 ? Array.Empty<string>() : offered;
    }

    /// <summary>
    /// Serializes a <see cref="MacDataObject"/> into wire bytes for a requested Xdnd MIME type
    /// (<c>text/uri-list</c>, <c>image/png</c>, <c>text/html</c>, <c>text/rtf</c>/<c>application/rtf</c>,
    /// <c>text/plain;charset=utf-8</c>, <c>UTF8_STRING</c>, <c>text/plain</c>, or <c>STRING</c>).
    /// </summary>
    public static byte[]? SerializeOutboundPayload(
        MacDataObject? dataObject,
        string? mimeType,
        byte[]? cachedPngBytes = null)
    {
        if (dataObject == null || dataObject.IsEmpty || string.IsNullOrWhiteSpace(mimeType))
            return null;

        string normalized = mimeType!.Trim();

        if (string.Equals(normalized, MimeUriList, StringComparison.OrdinalIgnoreCase))
        {
            if (dataObject.Files == null || dataObject.Files.Count == 0)
                return null;

            string uriList = EncodeXdndUriList(dataObject.Files);
            return uriList.Length > 0 ? Encoding.UTF8.GetBytes(uriList) : null;
        }

        if (string.Equals(normalized, MimeImagePng, StringComparison.OrdinalIgnoreCase))
        {
            if (cachedPngBytes != null && cachedPngBytes.Length > 0)
                return cachedPngBytes;

            return ResolveImagePngBytes(dataObject);
        }

        if (string.Equals(normalized, MimeTextHtml, StringComparison.OrdinalIgnoreCase))
        {
            return dataObject.Html != null ? Encoding.UTF8.GetBytes(dataObject.Html) : null;
        }

        if (string.Equals(normalized, MimeTextRtf, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, MimeApplicationRtf, StringComparison.OrdinalIgnoreCase))
        {
            return dataObject.Rtf != null ? Encoding.UTF8.GetBytes(dataObject.Rtf) : null;
        }

        if (string.Equals(normalized, MimeTextPlainUtf8, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, MimeUtf8String, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, MimeTextPlain, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(normalized, MimeString, StringComparison.OrdinalIgnoreCase))
        {
            string? text = dataObject.Text;
            if (string.IsNullOrEmpty(text) && dataObject.Files != null && dataObject.Files.Count > 0)
                text = string.Join("\n", dataObject.Files);

            if (text == null)
                return null;

            return string.Equals(normalized, MimeString, StringComparison.OrdinalIgnoreCase)
                ? EncodeLatin1(text)
                : Encoding.UTF8.GetBytes(text);
        }

        // Allow custom MIME byte arrays stored directly in MacDataObject.
        byte[]? customBytes = dataObject.GetData<byte[]>(normalized);
        if (customBytes != null)
            return customBytes;

        return null;
    }

    /// <summary>
    /// Selects the canonical set of rich inbound MIME types to request from a drag source based on
    /// the offered MIME names (supporting URI-list, PNG image, HTML, RTF, and best UTF-8/plain text).
    /// </summary>
    public static IReadOnlyList<string> SelectInboundMimeTypesToFetch(IReadOnlyList<string>? offeredMimeTypes)
    {
        if (offeredMimeTypes == null || offeredMimeTypes.Count == 0)
            return Array.Empty<string>();

        string? uriList = null;
        string? imagePng = null;
        string? html = null;
        string? rtf = null;
        string? bestText = null;
        int bestTextRank = int.MaxValue;

        for (int i = 0; i < offeredMimeTypes.Count; i++)
        {
            string? raw = offeredMimeTypes[i];
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            string mime = raw!.Trim();
            if (uriList == null && string.Equals(mime, MimeUriList, StringComparison.OrdinalIgnoreCase))
            {
                uriList = mime;
            }
            else if (imagePng == null && string.Equals(mime, MimeImagePng, StringComparison.OrdinalIgnoreCase))
            {
                imagePng = mime;
            }
            else if (html == null && string.Equals(mime, MimeTextHtml, StringComparison.OrdinalIgnoreCase))
            {
                html = mime;
            }
            else if (string.Equals(mime, MimeTextRtf, StringComparison.OrdinalIgnoreCase))
            {
                rtf = mime;
            }
            else if (rtf == null && string.Equals(mime, MimeApplicationRtf, StringComparison.OrdinalIgnoreCase))
            {
                rtf = mime;
            }
            else
            {
                int rank = GetTextMimePreferenceRank(mime);
                if (rank < bestTextRank)
                {
                    bestTextRank = rank;
                    bestText = mime;
                }
            }
        }

        var selected = new List<string>(5);
        if (uriList != null) selected.Add(uriList);
        if (imagePng != null) selected.Add(imagePng);
        if (html != null) selected.Add(html);
        if (rtf != null) selected.Add(rtf);
        if (bestText != null) selected.Add(bestText);

        return selected.Count == 0 ? Array.Empty<string>() : selected;
    }

    /// <summary>
    /// Builds a lightweight preview <see cref="MacDataObject"/> advertising the rich formats offered
    /// during <c>XdndEnter</c>/<c>XdndPosition</c> hover before the drop payload is fetched.
    /// </summary>
    public static MacDataObject BuildInboundPreviewDataObject(IReadOnlyList<string>? offeredMimeTypes)
    {
        var preview = new MacDataObject();
        if (offeredMimeTypes == null || offeredMimeTypes.Count == 0)
            return preview;

        for (int i = 0; i < offeredMimeTypes.Count; i++)
        {
            string? raw = offeredMimeTypes[i];
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            string mime = raw!.Trim();
            if (string.Equals(mime, MimeUriList, StringComparison.OrdinalIgnoreCase))
            {
                preview.SetData(MacDataFormats.Files, Array.Empty<string>());
            }
            else if (string.Equals(mime, MimeImagePng, StringComparison.OrdinalIgnoreCase))
            {
                if (!preview.ContainsFormat(MacDataFormats.ImagePng))
                    preview.SetData(MacDataFormats.ImagePng, Array.Empty<byte>());
            }
            else if (string.Equals(mime, MimeTextHtml, StringComparison.OrdinalIgnoreCase))
            {
                preview.Html ??= string.Empty;
            }
            else if (string.Equals(mime, MimeTextRtf, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(mime, MimeApplicationRtf, StringComparison.OrdinalIgnoreCase))
            {
                preview.Rtf ??= string.Empty;
            }
            else if (GetTextMimePreferenceRank(mime) < int.MaxValue)
            {
                preview.Text ??= string.Empty;
            }
        }

        return preview;
    }

    /// <summary>
    /// Decodes a single inbound Xdnd MIME payload into a new <see cref="MacDataObject"/>.
    /// </summary>
    public static MacDataObject DecodeInboundPayload(string? mimeType, byte[]? payloadBytes)
    {
        var data = new MacDataObject();
        PopulateInboundPayload(data, mimeType, payloadBytes);
        return data;
    }

    /// <summary>
    /// Decodes an inbound Xdnd MIME payload (<c>text/uri-list</c>, <c>image/png</c>, <c>text/html</c>,
    /// <c>text/rtf</c>/<c>application/rtf</c>, or UTF-8/plain text) and merges it into <paramref name="target"/>.
    /// </summary>
    public static void PopulateInboundPayload(MacDataObject target, string? mimeType, byte[]? payloadBytes)
    {
        if (target == null || string.IsNullOrWhiteSpace(mimeType) || payloadBytes == null || payloadBytes.Length == 0)
            return;

        string mime = mimeType!.Trim();

        if (string.Equals(mime, MimeUriList, StringComparison.OrdinalIgnoreCase))
        {
            string rawUriList = DecodeUtf8Text(payloadBytes);
            IReadOnlyList<string> paths = ParseXdndUriList(rawUriList);
            if (paths.Count > 0)
                target.Files = paths;
            return;
        }

        if (string.Equals(mime, MimeImagePng, StringComparison.OrdinalIgnoreCase))
        {
            MacImageSource? img = X11Clipboard.DecodeImageFromPng(payloadBytes);
            if (img != null)
                target.Image = img;
            return;
        }

        if (string.Equals(mime, MimeTextHtml, StringComparison.OrdinalIgnoreCase))
        {
            string html = DecodeHtmlPayload(payloadBytes);
            if (html.Length > 0)
                target.Html = html;
            return;
        }

        if (string.Equals(mime, MimeTextRtf, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(mime, MimeApplicationRtf, StringComparison.OrdinalIgnoreCase))
        {
            string rtf = DecodeUtf8Text(payloadBytes);
            if (rtf.Length > 0)
                target.Rtf = rtf;
            return;
        }

        if (string.Equals(mime, MimeString, StringComparison.OrdinalIgnoreCase))
        {
            string latin1 = DecodeLatin1(payloadBytes, 0, payloadBytes.Length).TrimEnd('\0');
            if (latin1.Length > 0 && target.Text == null)
                target.Text = latin1;
            return;
        }

        if (GetTextMimePreferenceRank(mime) < int.MaxValue)
        {
            string text = DecodeUtf8Text(payloadBytes);
            if (text.Length > 0)
                target.Text = text;
        }
    }

    // =========================================================================
    // 2. Live X11 Window Discovery & Rich Inbound Xdnd Helpers
    // =========================================================================

    /// <summary>
    /// Recursively walks the X11 window hierarchy under <paramref name="rootWindow"/> from topmost to
    /// bottommost at root coordinates (<paramref name="rootX"/>, <paramref name="rootY"/>) using
    /// <c>XQueryTree</c> and <c>XTranslateCoordinates</c>, returning the topmost viewable
    /// <c>XdndAware</c> window (or its validated <c>XdndProxy</c> target), or <see cref="IntPtr.Zero"/>
    /// when none matches or when running on a non-Linux host.
    /// </summary>
    public static IntPtr FindXdndAwareWindow(IntPtr display, IntPtr rootWindow, int rootX, int rootY)
    {
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero || rootWindow == IntPtr.Zero)
            return IntPtr.Zero;

        try
        {
            IntPtr xdndAwareAtom = X11Native.XInternAtom(display, "XdndAware", false);
            if (xdndAwareAtom == IntPtr.Zero)
                return IntPtr.Zero;

            IntPtr xdndProxyAtom = X11Native.XInternAtom(display, "XdndProxy", false);
            return FindXdndAwareWindowCore(
                display,
                rootWindow,
                rootWindow,
                rootX,
                rootY,
                xdndAwareAtom,
                xdndProxyAtom,
                out IntPtr messageWindow,
                out _,
                depth: 0) != IntPtr.Zero
                ? messageWindow
                : IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Reads the <c>XdndTypeList</c> (<c>XA_ATOM</c>) property from <paramref name="sourceWindow"/>.
    /// Returns an empty array on non-Linux hosts, invalid handles, or when the property is absent.
    /// </summary>
    public static IntPtr[] ReadXdndTypeListProperty(
        IntPtr display,
        IntPtr sourceWindow,
        IntPtr xdndTypeListAtom = default)
    {
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero || sourceWindow == IntPtr.Zero)
            return Array.Empty<IntPtr>();

        IntPtr propData = IntPtr.Zero;
        try
        {
            IntPtr typeListAtom = xdndTypeListAtom != IntPtr.Zero
                ? xdndTypeListAtom
                : X11Native.XInternAtom(display, "XdndTypeList", false);
            if (typeListAtom == IntPtr.Zero)
                return Array.Empty<IntPtr>();

            int status = X11Native.XGetWindowProperty(
                display,
                sourceWindow,
                typeListAtom,
                IntPtr.Zero,
                new IntPtr(MaxTypeListAtoms),
                false,
                new IntPtr(X11Native.XA_ATOM),
                out _,
                out int actualFormat,
                out IntPtr nitems,
                out _,
                out propData);

            if (status != 0 || propData == IntPtr.Zero || actualFormat != 32)
                return Array.Empty<IntPtr>();

            long countLong = nitems.ToInt64();
            if (countLong <= 0)
                return Array.Empty<IntPtr>();

            int count = (int)Math.Min(MaxTypeListAtoms, countLong);
            IntPtr[] atoms = new IntPtr[count];
            Marshal.Copy(propData, atoms, 0, count);
            return atoms;
        }
        catch
        {
            return Array.Empty<IntPtr>();
        }
        finally
        {
            if (propData != IntPtr.Zero)
            {
                try { X11Native.XFree(propData); } catch { }
            }
        }
    }

    /// <summary>
    /// Reads an inbound X11 selection property from <paramref name="targetWindow"/>, seamlessly
    /// handling both single-shot properties and multi-chunk ICCCM <c>INCR</c> transfers up to
    /// <paramref name="maxBytes"/> (assembled via <see cref="AssembleIncrChunks"/>) while preserving
    /// unrelated <c>PropertyNotify</c> events via <c>XPutBackEvent</c>.
    /// </summary>
    public static byte[]? ReadSelectionPropertyWithIncr(
        IntPtr display,
        IntPtr targetWindow,
        IntPtr propertyAtom,
        IntPtr incrAtom = default,
        int maxBytes = DefaultMaxIncrBytes,
        int chunkTimeoutMs = DefaultIncrChunkTimeoutMs,
        int totalTimeoutMs = DefaultIncrTotalTimeoutMs)
    {
        if (!PlatformInfo.IsLinux ||
            display == IntPtr.Zero ||
            targetWindow == IntPtr.Zero ||
            propertyAtom == IntPtr.Zero ||
            maxBytes <= 0)
        {
            return null;
        }

        IntPtr propData = IntPtr.Zero;
        try
        {
            IntPtr resolvedIncrAtom = incrAtom != IntPtr.Zero
                ? incrAtom
                : X11Native.XInternAtom(display, "INCR", false);

            int status = X11Native.XGetWindowProperty(
                display,
                targetWindow,
                propertyAtom,
                IntPtr.Zero,
                new IntPtr(PropertyReadWords),
                false,
                IntPtr.Zero,
                out IntPtr actualType,
                out int actualFormat,
                out IntPtr nitems,
                out IntPtr bytesAfter,
                out propData);

            if (status != 0)
                return null;

            if (resolvedIncrAtom != IntPtr.Zero && actualType == resolvedIncrAtom)
            {
                if (propData != IntPtr.Zero)
                {
                    X11Native.XFree(propData);
                    propData = IntPtr.Zero;
                }

                return ReadIncrPropertyChunks(
                    display,
                    targetWindow,
                    propertyAtom,
                    maxBytes,
                    chunkTimeoutMs > 0 ? chunkTimeoutMs : DefaultIncrChunkTimeoutMs,
                    totalTimeoutMs > 0 ? totalTimeoutMs : DefaultIncrTotalTimeoutMs);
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
                    if (propData == IntPtr.Zero || initialCount > maxBytes)
                        return null;

                    int len = (int)initialCount;
                    byte[] buffer = new byte[len];
                    Marshal.Copy(propData, buffer, 0, len);
                    return buffer;
                }

                var chunks = new List<byte[]>(4);
                long runningTotal = 0;

                if (initialCount > 0)
                {
                    if (propData == IntPtr.Zero || initialCount > maxBytes)
                        return null;

                    int firstLen = (int)initialCount;
                    byte[] firstChunk = new byte[firstLen];
                    Marshal.Copy(propData, firstChunk, 0, firstLen);
                    chunks.Add(firstChunk);
                    runningTotal += firstLen;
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
                        display,
                        targetWindow,
                        propertyAtom,
                        LongToIntPtr(wordOffset),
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

                        if (nextData == IntPtr.Zero || runningTotal + sliceCount > maxBytes)
                            return null;

                        int sliceLen = (int)sliceCount;
                        byte[] slice = new byte[sliceLen];
                        Marshal.Copy(nextData, slice, 0, sliceLen);
                        chunks.Add(slice);
                        runningTotal += sliceLen;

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

                return AssembleIncrChunks(chunks, maxBytes);
            }
            finally
            {
                if (propData != IntPtr.Zero)
                {
                    X11Native.XFree(propData);
                    propData = IntPtr.Zero;
                }

                X11Native.XDeleteProperty(display, targetWindow, propertyAtom);
                X11Native.XFlush(display);
            }
        }
        catch
        {
            if (propData != IntPtr.Zero)
            {
                try { X11Native.XFree(propData); } catch { }
            }

            return null;
        }
    }

    /// <summary>
    /// Requests and decodes all supported rich formats (<c>text/uri-list</c>, <c>image/png</c>,
    /// <c>text/html</c>, <c>text/rtf</c>/<c>application/rtf</c>, and UTF-8/plain text — including
    /// ICCCM <c>INCR</c> transfers) from <c>XdndSelection</c> into a populated <see cref="MacDataObject"/>.
    /// Safely returns an empty <see cref="MacDataObject"/> on non-Linux hosts or invalid handles.
    /// </summary>
    public MacDataObject ReadInboundDropData(
        IntPtr display,
        IntPtr targetWindow,
        IReadOnlyList<IntPtr>? offeredTypes,
        IntPtr dropTimestamp,
        int maxBytes = DefaultMaxIncrBytes)
    {
        var result = new MacDataObject();
        if (!PlatformInfo.IsLinux ||
            display == IntPtr.Zero ||
            targetWindow == IntPtr.Zero ||
            offeredTypes == null ||
            offeredTypes.Count == 0 ||
            maxBytes <= 0)
        {
            return result;
        }

        try
        {
            XdndAtoms atoms = GetOrInternAtoms(display);
            if (atoms.XdndSelection == IntPtr.Zero || atoms.TransferProperty == IntPtr.Zero)
                return result;

            var mimeToAtom = new Dictionary<string, IntPtr>(offeredTypes.Count, StringComparer.OrdinalIgnoreCase);
            var mimeNames = new List<string>(offeredTypes.Count);

            for (int i = 0; i < offeredTypes.Count; i++)
            {
                IntPtr atom = offeredTypes[i];
                if (atom == IntPtr.Zero)
                    continue;

                string? name = X11Native.TryGetAtomName(display, atom);
                if (string.IsNullOrWhiteSpace(name))
                    continue;

                string trimmed = name!.Trim();
                if (!mimeToAtom.ContainsKey(trimmed))
                {
                    mimeToAtom[trimmed] = atom;
                    mimeNames.Add(trimmed);
                }
            }

            IReadOnlyList<string> selectedMimes = SelectInboundMimeTypesToFetch(mimeNames);
            IntPtr effectiveTimestamp = dropTimestamp != IntPtr.Zero
                ? dropTimestamp
                : new IntPtr(X11Native.CurrentTime);

            for (int i = 0; i < selectedMimes.Count; i++)
            {
                string mime = selectedMimes[i];
                if (!mimeToAtom.TryGetValue(mime, out IntPtr targetAtom) || targetAtom == IntPtr.Zero)
                    continue;

                IntPtr? notifiedProperty = RequestInboundSelectionProperty(
                    display,
                    targetWindow,
                    atoms.XdndSelection,
                    targetAtom,
                    atoms.TransferProperty,
                    effectiveTimestamp);

                if (!notifiedProperty.HasValue || notifiedProperty.Value == IntPtr.Zero)
                    continue;

                byte[]? bytes = ReadSelectionPropertyWithIncr(
                    display,
                    targetWindow,
                    notifiedProperty.Value,
                    atoms.Incr,
                    maxBytes);

                if (bytes != null && bytes.Length > 0)
                    PopulateInboundPayload(result, mime, bytes);
            }
        }
        catch
        {
            // Return whatever formats were decoded before the peer disconnected.
        }

        return result;
    }

    // =========================================================================
    // 3. Outbound Xdnd v5 Source Drag Loop
    // =========================================================================

    /// <summary>
    /// Executes a complete outbound Xdnd v5 source drag loop on <paramref name="display"/> from
    /// <paramref name="sourceWindow"/>, advertising matching MIME atoms (<c>text/uri-list</c>,
    /// <c>text/plain;charset=utf-8</c>, <c>UTF8_STRING</c>, <c>text/html</c>, <c>image/png</c>,
    /// <c>text/rtf</c>) on <c>XdndSelection</c> and <c>XdndTypeList</c>, grabbing the pointer,
    /// tracking <c>XdndAware</c> targets recursively via <see cref="FindXdndAwareWindow"/>,
    /// exchanging <c>XdndEnter</c>/<c>XdndPosition</c>/<c>XdndStatus</c>/<c>XdndLeave</c>/<c>XdndDrop</c>,
    /// serving <c>SelectionRequest</c> (with ICCCM <c>INCR</c> chunking when payloads exceed 256 KiB),
    /// waiting up to 1.5 seconds for <c>XdndFinished</c>, and reliably ungrabbing the pointer and
    /// cleaning up <c>XdndTypeList</c> in <c>finally</c>.
    /// Safely returns <see cref="MacDragDropEffects.None"/> on non-Linux hosts or invalid handles.
    /// </summary>
    public MacDragDropEffects StartOutboundDrag(
        IntPtr display,
        IntPtr sourceWindow,
        MacDataObject dataObject,
        MacDragDropEffects allowedEffects,
        Func<bool>? pumpEventCallback = null)
    {
        if (!PlatformInfo.IsLinux ||
            display == IntPtr.Zero ||
            sourceWindow == IntPtr.Zero ||
            dataObject == null ||
            dataObject.IsEmpty ||
            (allowedEffects & MacDragDropEffects.All) == MacDragDropEffects.None)
        {
            return MacDragDropEffects.None;
        }

        MacDragDropEffects maskedAllowed = allowedEffects & MacDragDropEffects.All;
        XdndAtoms atoms = GetOrInternAtoms(display);
        if (atoms.XdndSelection == IntPtr.Zero ||
            atoms.XdndAware == IntPtr.Zero ||
            atoms.XdndEnter == IntPtr.Zero ||
            atoms.XdndPosition == IntPtr.Zero ||
            atoms.XdndStatus == IntPtr.Zero ||
            atoms.XdndDrop == IntPtr.Zero ||
            atoms.XdndLeave == IntPtr.Zero ||
            atoms.XdndFinished == IntPtr.Zero ||
            atoms.XdndTypeList == IntPtr.Zero)
        {
            return MacDragDropEffects.None;
        }

        MacDataObject payloadSnapshot = dataObject.Clone();
        byte[]? cachedPngBytes = ResolveImagePngBytes(payloadSnapshot);
        IntPtr[] offeredAtoms = BuildOfferedAtomList(payloadSnapshot, cachedPngBytes, atoms);
        if (offeredAtoms.Length == 0)
            return MacDragDropEffects.None;

        bool typeListSet = false;
        bool ownsSelection = false;
        bool pointerGrabbed = false;
        bool keyboardGrabbed = false;
        var activeIncrTransfers = new List<OutboundIncrTransfer>(2);

        try
        {
            int screen = X11Native.XDefaultScreen(display);
            IntPtr rootWindow = X11Native.XRootWindow(display, screen);
            if (rootWindow == IntPtr.Zero)
                return MacDragDropEffects.None;

            // Publish XdndTypeList on sourceWindow and take ownership of XdndSelection.
            if (WriteAtomArrayProperty(display, sourceWindow, atoms.XdndTypeList, offeredAtoms))
                typeListSet = true;

            X11Native.XSetSelectionOwner(
                display,
                atoms.XdndSelection,
                sourceWindow,
                new IntPtr(X11Native.CurrentTime));
            X11Native.XFlush(display);

            ownsSelection = X11Native.XGetSelectionOwner(display, atoms.XdndSelection) == sourceWindow;
            if (!ownsSelection)
                return MacDragDropEffects.None;

            uint pointerGrabMask = (uint)(X11Native.ButtonReleaseMask | X11Native.PointerMotionMask | X11Native.ButtonPressMask);
            int grabResult = XGrabPointer(
                display,
                sourceWindow,
                ownerEvents: false,
                pointerGrabMask,
                GrabModeAsync,
                GrabModeAsync,
                IntPtr.Zero,
                IntPtr.Zero,
                new IntPtr(X11Native.CurrentTime));

            if (grabResult != GrabSuccess)
                return MacDragDropEffects.None;

            pointerGrabbed = true;

            // Best-effort keyboard grab for Escape cancel and live modifier action updates.
            keyboardGrabbed = XGrabKeyboard(
                display,
                sourceWindow,
                ownerEvents: false,
                GrabModeAsync,
                GrabModeAsync,
                new IntPtr(X11Native.CurrentTime)) == GrabSuccess;

            X11Native.XFlush(display);

            // Seed initial cursor position and modifiers.
            int lastRootX = 0;
            int lastRootY = 0;
            uint lastStateMask = 0;
            X11Native.XQueryPointer(
                display,
                rootWindow,
                out _,
                out _,
                out lastRootX,
                out lastRootY,
                out _,
                out _,
                out lastStateMask);

            IntPtr currentTargetWindow = IntPtr.Zero;
            IntPtr currentMessageWindow = IntPtr.Zero;
            int currentTargetVersion = XdndProtocolVersion;
            bool targetAccepted = false;
            bool targetWantsPosition = true;
            int noPosRectX = 0;
            int noPosRectY = 0;
            int noPosRectW = 0;
            int noPosRectH = 0;
            MacDragDropEffects acceptedEffect = MacDragDropEffects.None;
            IntPtr lastRequestedActionAtom = IntPtr.Zero;
            bool awaitingStatus = false;
            long lastPositionSentTicks = 0;

            bool hasPendingMotion = true;
            int pendingRootX = lastRootX;
            int pendingRootY = lastRootY;
            uint pendingStateMask = lastStateMask;
            IntPtr pendingTimestamp = new IntPtr(X11Native.CurrentTime);

            bool cancelled = false;
            bool buttonReleased = false;
            bool selectionServed = false;
            IntPtr dropTimestamp = new IntPtr(X11Native.CurrentTime);

            double ticksPerMs = Stopwatch.Frequency / 1000.0;

            // Active drag motion loop.
            while (!cancelled && !buttonReleased)
            {
                bool hadActivity = false;

                // 1. Service XdndSelection requests (some targets inspect data on hover).
                if (PumpOutboundSelectionRequests(
                        display,
                        sourceWindow,
                        atoms,
                        payloadSnapshot,
                        cachedPngBytes,
                        offeredAtoms,
                        activeIncrTransfers))
                {
                    selectionServed = true;
                    hadActivity = true;
                }

                // 2. Check SelectionClear on XdndSelection.
                if (PumpOutboundSelectionClear(display, atoms.XdndSelection))
                {
                    ownsSelection = false;
                    cancelled = true;
                    break;
                }

                // 3. Advance active outbound INCR chunked transfers.
                if (activeIncrTransfers.Count > 0 && PumpOutboundIncrTransfers(display, activeIncrTransfers))
                {
                    hadActivity = true;
                }

                // 4. Process incoming XdndStatus client messages for sourceWindow.
                if (PumpXdndStatusMessages(
                        display,
                        sourceWindow,
                        atoms,
                        currentTargetWindow,
                        currentMessageWindow,
                        maskedAllowed,
                        ref targetAccepted,
                        ref targetWantsPosition,
                        ref noPosRectX,
                        ref noPosRectY,
                        ref noPosRectW,
                        ref noPosRectH,
                        ref acceptedEffect,
                        ref awaitingStatus))
                {
                    hadActivity = true;
                }

                // 5. Process keyboard events (Escape cancels; modifier keys refresh requested action).
                if (keyboardGrabbed)
                {
                    bool modifierChanged = false;
                    while (XCheckTypedEvent(display, X11Native.KeyPress, out X11Native.XEvent keyPressEv))
                    {
                        hadActivity = true;
                        X11Native.XKeyEvent keyEv = keyPressEv.KeyEvent;
                        ulong keySym = unchecked((ulong)X11Native.XLookupKeysym(ref keyEv, 0).ToInt64());
                        if (keySym == X11Native.XK_Escape)
                        {
                            cancelled = true;
                            break;
                        }

                        modifierChanged = true;
                    }

                    if (cancelled)
                        break;

                    while (XCheckTypedEvent(display, X11Native.KeyRelease, out _))
                    {
                        hadActivity = true;
                        modifierChanged = true;
                    }

                    if (modifierChanged &&
                        X11Native.XQueryPointer(
                            display,
                            rootWindow,
                            out _,
                            out _,
                            out int qx,
                            out int qy,
                            out _,
                            out _,
                            out uint qMask) != 0)
                    {
                        pendingRootX = qx;
                        pendingRootY = qy;
                        pendingStateMask = qMask;
                        pendingTimestamp = new IntPtr(X11Native.CurrentTime);
                        hasPendingMotion = true;
                    }
                }

                // 6. Coalesce MotionNotify events to the latest pointer coordinates.
                while (XCheckTypedEvent(display, X11Native.MotionNotify, out X11Native.XEvent motionEv))
                {
                    hadActivity = true;
                    pendingRootX = motionEv.MotionEvent.x_root;
                    pendingRootY = motionEv.MotionEvent.y_root;
                    pendingStateMask = motionEv.MotionEvent.state;
                    pendingTimestamp = motionEv.MotionEvent.time;
                    hasPendingMotion = true;
                }

                // 7. Drain ButtonPress (ignore extra clicks during grab) & detect ButtonRelease.
                while (XCheckTypedEvent(display, X11Native.ButtonPress, out _))
                {
                    hadActivity = true;
                }

                if (XCheckTypedEvent(display, X11Native.ButtonRelease, out X11Native.XEvent releaseEv))
                {
                    hadActivity = true;
                    pendingRootX = releaseEv.ButtonEvent.x_root;
                    pendingRootY = releaseEv.ButtonEvent.y_root;
                    pendingStateMask = releaseEv.ButtonEvent.state;
                    dropTimestamp = releaseEv.ButtonEvent.time != IntPtr.Zero
                        ? releaseEv.ButtonEvent.time
                        : new IntPtr(X11Native.CurrentTime);
                    pendingTimestamp = dropTimestamp;
                    hasPendingMotion = true;
                    buttonReleased = true;
                }

                // 8. Dispatch XdndLeave / XdndEnter / XdndPosition for latest coordinates.
                if (hasPendingMotion && !cancelled)
                {
                    IntPtr newTarget = FindXdndAwareWindowCore(
                        display,
                        rootWindow,
                        rootWindow,
                        pendingRootX,
                        pendingRootY,
                        atoms.XdndAware,
                        atoms.XdndProxy,
                        out IntPtr newMessageWindow,
                        out int newVersion,
                        depth: 0);

                    if (newMessageWindow != currentMessageWindow)
                    {
                        if (currentMessageWindow != IntPtr.Zero)
                            SendXdndLeave(display, currentMessageWindow, sourceWindow, atoms.XdndLeave);

                        currentTargetWindow = newTarget;
                        currentMessageWindow = newMessageWindow;
                        currentTargetVersion = newVersion > 0
                            ? Math.Min(XdndProtocolVersion, newVersion)
                            : XdndProtocolVersion;
                        targetAccepted = false;
                        targetWantsPosition = true;
                        noPosRectX = 0;
                        noPosRectY = 0;
                        noPosRectW = 0;
                        noPosRectH = 0;
                        acceptedEffect = MacDragDropEffects.None;
                        lastRequestedActionAtom = IntPtr.Zero;
                        awaitingStatus = false;

                        if (currentMessageWindow != IntPtr.Zero)
                        {
                            SendXdndEnter(
                                display,
                                currentMessageWindow,
                                sourceWindow,
                                currentTargetVersion,
                                offeredAtoms,
                                atoms.XdndEnter);

                            IntPtr actionAtom = ResolveRequestedActionAtom(pendingStateMask, maskedAllowed, atoms);
                            SendXdndPosition(
                                display,
                                currentMessageWindow,
                                sourceWindow,
                                pendingRootX,
                                pendingRootY,
                                pendingTimestamp,
                                actionAtom,
                                atoms.XdndPosition);

                            lastRequestedActionAtom = actionAtom;
                            awaitingStatus = true;
                            lastPositionSentTicks = Stopwatch.GetTimestamp();
                        }

                        hasPendingMotion = false;
                        hadActivity = true;
                    }
                    else if (currentMessageWindow != IntPtr.Zero)
                    {
                        if (awaitingStatus &&
                            ticksPerMs > 0.0 &&
                            ((Stopwatch.GetTimestamp() - lastPositionSentTicks) / ticksPerMs) >= PositionAckSafetyTimeoutMs)
                        {
                            awaitingStatus = false;
                        }

                        if (!awaitingStatus)
                        {
                            IntPtr actionAtom = ResolveRequestedActionAtom(pendingStateMask, maskedAllowed, atoms);
                            bool suppressedByRect = !targetWantsPosition &&
                                                    noPosRectW > 0 &&
                                                    noPosRectH > 0 &&
                                                    actionAtom == lastRequestedActionAtom &&
                                                    pendingRootX >= noPosRectX &&
                                                    pendingRootX < noPosRectX + noPosRectW &&
                                                    pendingRootY >= noPosRectY &&
                                                    pendingRootY < noPosRectY + noPosRectH;

                            if (!suppressedByRect)
                            {
                                SendXdndPosition(
                                    display,
                                    currentMessageWindow,
                                    sourceWindow,
                                    pendingRootX,
                                    pendingRootY,
                                    pendingTimestamp,
                                    actionAtom,
                                    atoms.XdndPosition);

                                lastRequestedActionAtom = actionAtom;
                                awaitingStatus = true;
                                lastPositionSentTicks = Stopwatch.GetTimestamp();
                                hadActivity = true;
                            }

                            hasPendingMotion = false;
                        }
                    }
                    else
                    {
                        hasPendingMotion = false;
                    }
                }

                // 9. Allow host event loop / UI preview pumping and cooperative cancellation.
                if (pumpEventCallback != null && !pumpEventCallback())
                {
                    cancelled = true;
                    break;
                }

                if (!cancelled && !buttonReleased && !hadActivity)
                {
                    WaitBrieflyForX11Events(display);
                }
            }

            // Release pointer & keyboard grabs immediately once the drag gesture ends so the
            // target application and desktop remain completely responsive during data transfer.
            ReleaseInputGrabs(display, ref pointerGrabbed, ref keyboardGrabbed);

            if (cancelled || currentMessageWindow == IntPtr.Zero)
            {
                if (currentMessageWindow != IntPtr.Zero)
                    SendXdndLeave(display, currentMessageWindow, sourceWindow, atoms.XdndLeave);
                return MacDragDropEffects.None;
            }

            // If a rapid release happened while waiting for the latest XdndStatus, give the target
            // a short grace window to confirm acceptance before sending XdndDrop or XdndLeave.
            if (awaitingStatus)
            {
                var statusWait = Stopwatch.StartNew();
                while (awaitingStatus && statusWait.ElapsedMilliseconds < PendingStatusGraceTimeoutMs)
                {
                    if (PumpOutboundSelectionRequests(
                            display,
                            sourceWindow,
                            atoms,
                            payloadSnapshot,
                            cachedPngBytes,
                            offeredAtoms,
                            activeIncrTransfers))
                    {
                        selectionServed = true;
                    }

                    if (activeIncrTransfers.Count > 0)
                        PumpOutboundIncrTransfers(display, activeIncrTransfers);

                    PumpXdndStatusMessages(
                        display,
                        sourceWindow,
                        atoms,
                        currentTargetWindow,
                        currentMessageWindow,
                        maskedAllowed,
                        ref targetAccepted,
                        ref targetWantsPosition,
                        ref noPosRectX,
                        ref noPosRectY,
                        ref noPosRectW,
                        ref noPosRectH,
                        ref acceptedEffect,
                        ref awaitingStatus);

                    if (!awaitingStatus)
                        break;

                    if (pumpEventCallback != null && !pumpEventCallback())
                    {
                        SendXdndLeave(display, currentMessageWindow, sourceWindow, atoms.XdndLeave);
                        return MacDragDropEffects.None;
                    }

                    WaitBrieflyForX11Events(display);
                }
            }

            if (!targetAccepted || acceptedEffect == MacDragDropEffects.None)
            {
                SendXdndLeave(display, currentMessageWindow, sourceWindow, atoms.XdndLeave);
                return MacDragDropEffects.None;
            }

            // Target accepted the drop: send XdndDrop and wait up to 1.5s for XdndFinished while
            // servicing SelectionRequest and outbound INCR chunked transfers.
            SendXdndDrop(display, currentMessageWindow, sourceWindow, dropTimestamp, atoms.XdndDrop);

            var finishIdleTimer = Stopwatch.StartNew();
            var finishHardTimer = Stopwatch.StartNew();

            while (finishIdleTimer.ElapsedMilliseconds < FinishWaitTimeoutMs &&
                   finishHardTimer.ElapsedMilliseconds < FinishHardMaxTimeoutMs)
            {
                bool transferActivity = false;

                if (PumpOutboundSelectionRequests(
                        display,
                        sourceWindow,
                        atoms,
                        payloadSnapshot,
                        cachedPngBytes,
                        offeredAtoms,
                        activeIncrTransfers))
                {
                    selectionServed = true;
                    transferActivity = true;
                    finishIdleTimer.Restart();
                }

                if (activeIncrTransfers.Count > 0 && PumpOutboundIncrTransfers(display, activeIncrTransfers))
                {
                    transferActivity = true;
                    finishIdleTimer.Restart();
                }

                if (TryConsumeXdndFinished(
                        display,
                        sourceWindow,
                        atoms,
                        currentTargetWindow,
                        currentMessageWindow,
                        currentTargetVersion,
                        maskedAllowed,
                        acceptedEffect,
                        out MacDragDropEffects finishedEffect))
                {
                    return finishedEffect;
                }

                if (PumpOutboundSelectionClear(display, atoms.XdndSelection))
                    ownsSelection = false;

                if (pumpEventCallback != null && !pumpEventCallback())
                    break;

                if (!transferActivity)
                    WaitBrieflyForX11Events(display);
            }

            return selectionServed ? acceptedEffect : MacDragDropEffects.None;
        }
        catch
        {
            return MacDragDropEffects.None;
        }
        finally
        {
            CleanupOutboundIncrTransfers(display, activeIncrTransfers);
            ReleaseInputGrabs(display, ref pointerGrabbed, ref keyboardGrabbed);

            if (typeListSet && atoms.XdndTypeList != IntPtr.Zero)
            {
                try { X11Native.XDeleteProperty(display, sourceWindow, atoms.XdndTypeList); } catch { }
            }

            if (ownsSelection && atoms.XdndSelection != IntPtr.Zero)
            {
                try
                {
                    if (X11Native.XGetSelectionOwner(display, atoms.XdndSelection) == sourceWindow)
                    {
                        X11Native.XSetSelectionOwner(
                            display,
                            atoms.XdndSelection,
                            IntPtr.Zero,
                            new IntPtr(X11Native.CurrentTime));
                    }
                }
                catch
                {
                    // Ignore display teardown failures.
                }
            }

            try { X11Native.XFlush(display); } catch { }
        }
    }

    // =========================================================================
    // Internal X11 Helpers
    // =========================================================================

    private XdndAtoms GetOrInternAtoms(IntPtr display)
    {
        lock (_atomLock)
        {
            if (_cachedAtoms != null && _cachedAtomDisplay == display)
                return _cachedAtoms;

            var atoms = new XdndAtoms
            {
                XdndAware = X11Native.XInternAtom(display, "XdndAware", false),
                XdndProxy = X11Native.XInternAtom(display, "XdndProxy", false),
                XdndEnter = X11Native.XInternAtom(display, "XdndEnter", false),
                XdndPosition = X11Native.XInternAtom(display, "XdndPosition", false),
                XdndStatus = X11Native.XInternAtom(display, "XdndStatus", false),
                XdndLeave = X11Native.XInternAtom(display, "XdndLeave", false),
                XdndDrop = X11Native.XInternAtom(display, "XdndDrop", false),
                XdndFinished = X11Native.XInternAtom(display, "XdndFinished", false),
                XdndSelection = X11Native.XInternAtom(display, "XdndSelection", false),
                XdndTypeList = X11Native.XInternAtom(display, "XdndTypeList", false),
                XdndActionCopy = X11Native.XInternAtom(display, "XdndActionCopy", false),
                XdndActionMove = X11Native.XInternAtom(display, "XdndActionMove", false),
                XdndActionLink = X11Native.XInternAtom(display, "XdndActionLink", false),
                Targets = X11Native.XInternAtom(display, "TARGETS", false),
                Incr = X11Native.XInternAtom(display, "INCR", false),
                TransferProperty = X11Native.XInternAtom(display, "MACUI_XDND_DATA", false),
                TextUriList = X11Native.XInternAtom(display, MimeUriList, false),
                TextPlainUtf8 = X11Native.XInternAtom(display, MimeTextPlainUtf8, false),
                Utf8String = X11Native.XInternAtom(display, MimeUtf8String, false),
                TextPlain = X11Native.XInternAtom(display, MimeTextPlain, false),
                StringAtom = new IntPtr(X11Native.XA_STRING),
                TextHtml = X11Native.XInternAtom(display, MimeTextHtml, false),
                ImagePng = X11Native.XInternAtom(display, MimeImagePng, false),
                TextRtf = X11Native.XInternAtom(display, MimeTextRtf, false),
                ApplicationRtf = X11Native.XInternAtom(display, MimeApplicationRtf, false)
            };

            _cachedAtomDisplay = display;
            _cachedAtoms = atoms;
            return atoms;
        }
    }

    private static IntPtr FindXdndAwareWindowCore(
        IntPtr display,
        IntPtr rootWindow,
        IntPtr currentParent,
        int rootX,
        int rootY,
        IntPtr xdndAwareAtom,
        IntPtr xdndProxyAtom,
        out IntPtr messageWindow,
        out int xdndVersion,
        int depth)
    {
        messageWindow = IntPtr.Zero;
        xdndVersion = 0;

        if (depth > MaxWindowTreeDepth || currentParent == IntPtr.Zero)
            return IntPtr.Zero;

        if (XQueryTree(display, currentParent, out _, out _, out IntPtr childrenPtr, out uint childCount) == 0)
            return IntPtr.Zero;

        if (childrenPtr == IntPtr.Zero || childCount == 0)
        {
            if (childrenPtr != IntPtr.Zero)
                X11Native.XFree(childrenPtr);
            return IntPtr.Zero;
        }

        try
        {
            // XQueryTree returns children in bottom-to-top stacking order; iterate top-to-bottom.
            for (int i = (int)childCount - 1; i >= 0; i--)
            {
                IntPtr child = Marshal.ReadIntPtr(childrenPtr, i * IntPtr.Size);
                if (child == IntPtr.Zero)
                    continue;

                if (X11Native.XGetWindowAttributes(display, child, out X11Native.XWindowAttributes attrs) == 0)
                    continue;

                if (attrs.map_state != IsViewable || attrs.c_class == InputOnly)
                    continue;

                if (attrs.width <= 0 || attrs.height <= 0)
                    continue;

                if (!X11Native.XTranslateCoordinates(
                        display,
                        rootWindow,
                        child,
                        rootX,
                        rootY,
                        out int localX,
                        out int localY,
                        out _))
                {
                    continue;
                }

                if (localX < 0 || localY < 0 || localX >= attrs.width || localY >= attrs.height)
                    continue;

                // Validate optional XdndProxy redirection before checking direct XdndAware.
                if (xdndProxyAtom != IntPtr.Zero &&
                    TryResolveValidatedXdndProxy(display, child, xdndProxyAtom, xdndAwareAtom, out IntPtr proxyWin, out int proxyVer))
                {
                    messageWindow = proxyWin;
                    xdndVersion = proxyVer;
                    return child;
                }

                if (TryReadXdndAwareVersion(display, child, xdndAwareAtom, out int directVer))
                {
                    messageWindow = child;
                    xdndVersion = directVer;
                    return child;
                }

                IntPtr nested = FindXdndAwareWindowCore(
                    display,
                    rootWindow,
                    child,
                    rootX,
                    rootY,
                    xdndAwareAtom,
                    xdndProxyAtom,
                    out IntPtr nestedMessageWindow,
                    out int nestedVer,
                    depth + 1);

                if (nested != IntPtr.Zero)
                {
                    messageWindow = nestedMessageWindow;
                    xdndVersion = nestedVer;
                    return nested;
                }

                // Do not drop through an opaque managed non-XdndAware window onto an occluded window behind it;
                // override-redirect helper popups/tooltips that aren't XdndAware are skipped cleanly.
                if (attrs.override_redirect == 0)
                    return IntPtr.Zero;
            }
        }
        finally
        {
            X11Native.XFree(childrenPtr);
        }

        return IntPtr.Zero;
    }

    private static bool TryReadXdndAwareVersion(IntPtr display, IntPtr window, IntPtr xdndAwareAtom, out int version)
    {
        version = 0;
        IntPtr propData = IntPtr.Zero;
        try
        {
            int status = X11Native.XGetWindowProperty(
                display,
                window,
                xdndAwareAtom,
                IntPtr.Zero,
                new IntPtr(1),
                false,
                IntPtr.Zero,
                out IntPtr actualType,
                out int actualFormat,
                out IntPtr nitems,
                out _,
                out propData);

            if (status != 0 || actualType == IntPtr.Zero || actualFormat != 32 || propData == IntPtr.Zero || nitems.ToInt64() < 1)
                return false;

            long rawVer = Marshal.ReadIntPtr(propData).ToInt64();
            if (rawVer < MinSupportedXdndVersion)
                return false;

            version = rawVer > XdndProtocolVersion ? XdndProtocolVersion : (int)rawVer;
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (propData != IntPtr.Zero)
                X11Native.XFree(propData);
        }
    }

    private static bool TryResolveValidatedXdndProxy(
        IntPtr display,
        IntPtr window,
        IntPtr xdndProxyAtom,
        IntPtr xdndAwareAtom,
        out IntPtr proxyWindow,
        out int proxyVersion)
    {
        proxyWindow = IntPtr.Zero;
        proxyVersion = 0;

        if (!TryReadWindowPropertyHandle(display, window, xdndProxyAtom, out IntPtr candidate) || candidate == IntPtr.Zero)
            return false;

        // Per Xdnd v5 specification: proxy window must also carry XdndProxy pointing to itself
        // and advertise XdndAware to guard against stale proxy handles.
        if (!TryReadWindowPropertyHandle(display, candidate, xdndProxyAtom, out IntPtr backRef) || backRef != candidate)
            return false;

        if (!TryReadXdndAwareVersion(display, candidate, xdndAwareAtom, out int ver))
            return false;

        proxyWindow = candidate;
        proxyVersion = ver;
        return true;
    }

    private static bool TryReadWindowPropertyHandle(IntPtr display, IntPtr window, IntPtr propertyAtom, out IntPtr handle)
    {
        handle = IntPtr.Zero;
        IntPtr propData = IntPtr.Zero;
        try
        {
            int status = X11Native.XGetWindowProperty(
                display,
                window,
                propertyAtom,
                IntPtr.Zero,
                new IntPtr(1),
                false,
                new IntPtr(XA_WINDOW),
                out IntPtr actualType,
                out int actualFormat,
                out IntPtr nitems,
                out _,
                out propData);

            if (status != 0 || actualType == IntPtr.Zero || actualFormat != 32 || propData == IntPtr.Zero || nitems.ToInt64() < 1)
                return false;

            handle = Marshal.ReadIntPtr(propData);
            return handle != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (propData != IntPtr.Zero)
                X11Native.XFree(propData);
        }
    }

    private static IntPtr[] BuildOfferedAtomList(MacDataObject dataObject, byte[]? cachedPngBytes, XdndAtoms atoms)
    {
        var list = new List<IntPtr>(8);
        void AddIfValid(IntPtr atom)
        {
            if (atom != IntPtr.Zero && !list.Contains(atom))
                list.Add(atom);
        }

        bool hasFiles = dataObject.Files != null && dataObject.Files.Count > 0;
        bool hasImage = cachedPngBytes != null && cachedPngBytes.Length > 0;
        bool hasHtml = dataObject.Html != null;
        bool hasRtf = dataObject.Rtf != null;
        bool hasText = dataObject.Text != null || hasFiles;

        if (hasFiles)
            AddIfValid(atoms.TextUriList);
        if (hasImage)
            AddIfValid(atoms.ImagePng);
        if (hasHtml)
            AddIfValid(atoms.TextHtml);
        if (hasRtf)
            AddIfValid(atoms.TextRtf);

        if (hasText)
        {
            AddIfValid(atoms.TextPlainUtf8);
            AddIfValid(atoms.Utf8String);
            AddIfValid(atoms.TextPlain);
            AddIfValid(atoms.StringAtom);
        }

        return list.ToArray();
    }

    private static void SendXdndEnter(
        IntPtr display,
        IntPtr targetWindow,
        IntPtr sourceWindow,
        int version,
        IntPtr[] offeredAtoms,
        IntPtr xdndEnterAtom)
    {
        long flags = ((long)version << 24) | (offeredAtoms.Length > 3 ? 1L : 0L);

        var ev = new X11Native.XEvent();
        ev.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = display,
            window = targetWindow,
            message_type = xdndEnterAtom,
            format = 32,
            ptr1 = sourceWindow,
            ptr2 = LongToIntPtr(flags),
            ptr3 = offeredAtoms.Length > 0 ? offeredAtoms[0] : IntPtr.Zero,
            ptr4 = offeredAtoms.Length > 1 ? offeredAtoms[1] : IntPtr.Zero,
            ptr5 = offeredAtoms.Length > 2 ? offeredAtoms[2] : IntPtr.Zero
        };

        X11Native.XSendEvent(display, targetWindow, false, IntPtr.Zero, ref ev);
        X11Native.XFlush(display);
    }

    private static void SendXdndPosition(
        IntPtr display,
        IntPtr targetWindow,
        IntPtr sourceWindow,
        int rootX,
        int rootY,
        IntPtr timestamp,
        IntPtr actionAtom,
        IntPtr xdndPositionAtom)
    {
        long packedXY = PackXdndPositionXY(rootX, rootY);

        var ev = new X11Native.XEvent();
        ev.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = display,
            window = targetWindow,
            message_type = xdndPositionAtom,
            format = 32,
            ptr1 = sourceWindow,
            ptr2 = IntPtr.Zero,
            ptr3 = LongToIntPtr(packedXY),
            ptr4 = timestamp != IntPtr.Zero ? timestamp : new IntPtr(X11Native.CurrentTime),
            ptr5 = actionAtom
        };

        X11Native.XSendEvent(display, targetWindow, false, IntPtr.Zero, ref ev);
        X11Native.XFlush(display);
    }

    private static void SendXdndLeave(
        IntPtr display,
        IntPtr targetWindow,
        IntPtr sourceWindow,
        IntPtr xdndLeaveAtom)
    {
        var ev = new X11Native.XEvent();
        ev.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = display,
            window = targetWindow,
            message_type = xdndLeaveAtom,
            format = 32,
            ptr1 = sourceWindow,
            ptr2 = IntPtr.Zero,
            ptr3 = IntPtr.Zero,
            ptr4 = IntPtr.Zero,
            ptr5 = IntPtr.Zero
        };

        X11Native.XSendEvent(display, targetWindow, false, IntPtr.Zero, ref ev);
        X11Native.XFlush(display);
    }

    private static void SendXdndDrop(
        IntPtr display,
        IntPtr targetWindow,
        IntPtr sourceWindow,
        IntPtr timestamp,
        IntPtr xdndDropAtom)
    {
        var ev = new X11Native.XEvent();
        ev.ClientMessageEvent = new X11Native.XClientMessageEvent
        {
            type = X11Native.ClientMessage,
            display = display,
            window = targetWindow,
            message_type = xdndDropAtom,
            format = 32,
            ptr1 = sourceWindow,
            ptr2 = IntPtr.Zero,
            ptr3 = timestamp != IntPtr.Zero ? timestamp : new IntPtr(X11Native.CurrentTime),
            ptr4 = IntPtr.Zero,
            ptr5 = IntPtr.Zero
        };

        X11Native.XSendEvent(display, targetWindow, false, IntPtr.Zero, ref ev);
        X11Native.XFlush(display);
    }

    private static bool PumpXdndStatusMessages(
        IntPtr display,
        IntPtr sourceWindow,
        XdndAtoms atoms,
        IntPtr currentTargetWindow,
        IntPtr currentMessageWindow,
        MacDragDropEffects allowedEffects,
        ref bool targetAccepted,
        ref bool targetWantsPosition,
        ref int noPosRectX,
        ref int noPosRectY,
        ref int noPosRectW,
        ref int noPosRectH,
        ref MacDragDropEffects acceptedEffect,
        ref bool awaitingStatus)
    {
        bool receivedAny = false;
        List<X11Native.XEvent>? deferred = null;

        while (XCheckTypedEvent(display, X11Native.ClientMessage, out X11Native.XEvent ev))
        {
            X11Native.XClientMessageEvent msg = ev.ClientMessageEvent;
            if (msg.window == sourceWindow && msg.message_type == atoms.XdndStatus)
            {
                receivedAny = true;
                IntPtr replyWindow = msg.ptr1;
                if (currentTargetWindow != IntPtr.Zero &&
                    (replyWindow == currentTargetWindow || replyWindow == currentMessageWindow || replyWindow == IntPtr.Zero))
                {
                    long flags = msg.ptr2.ToInt64();
                    bool accepts = (flags & 1L) != 0;
                    targetWantsPosition = (flags & 2L) != 0;

                    (int rx, int ry) = UnpackXdndPositionXY(msg.ptr3.ToInt64());
                    long packedWH = msg.ptr4.ToInt64();
                    int rw = (int)((packedWH >> 16) & 0xFFFFL);
                    int rh = (int)(packedWH & 0xFFFFL);

                    noPosRectX = rx;
                    noPosRectY = ry;
                    noPosRectW = rw;
                    noPosRectH = rh;

                    if (accepts)
                    {
                        acceptedEffect = SelectPreferredXdndAction(
                            msg.ptr5,
                            atoms.XdndActionCopy,
                            atoms.XdndActionMove,
                            atoms.XdndActionLink,
                            allowedEffects);
                        targetAccepted = acceptedEffect != MacDragDropEffects.None;
                    }
                    else
                    {
                        acceptedEffect = MacDragDropEffects.None;
                        targetAccepted = false;
                    }

                    awaitingStatus = false;
                }
            }
            else
            {
                deferred ??= new List<X11Native.XEvent>(2);
                deferred.Add(ev);
            }
        }

        PutBackDeferredEvents(display, deferred);
        return receivedAny;
    }

    private static bool TryConsumeXdndFinished(
        IntPtr display,
        IntPtr sourceWindow,
        XdndAtoms atoms,
        IntPtr currentTargetWindow,
        IntPtr currentMessageWindow,
        int targetVersion,
        MacDragDropEffects allowedEffects,
        MacDragDropEffects lastAcceptedEffect,
        out MacDragDropEffects finishedEffect)
    {
        finishedEffect = MacDragDropEffects.None;
        bool found = false;
        List<X11Native.XEvent>? deferred = null;

        while (XCheckTypedEvent(display, X11Native.ClientMessage, out X11Native.XEvent ev))
        {
            X11Native.XClientMessageEvent msg = ev.ClientMessageEvent;
            if (!found &&
                msg.window == sourceWindow &&
                msg.message_type == atoms.XdndFinished &&
                (msg.ptr1 == currentTargetWindow || msg.ptr1 == currentMessageWindow || msg.ptr1 == IntPtr.Zero))
            {
                found = true;
                if (targetVersion >= XdndProtocolVersion)
                {
                    long flags = msg.ptr2.ToInt64();
                    bool accepted = (flags & 1L) != 0;
                    if (!accepted)
                    {
                        finishedEffect = MacDragDropEffects.None;
                    }
                    else if (msg.ptr3 != IntPtr.Zero)
                    {
                        MacDragDropEffects resolved = SelectPreferredXdndAction(
                            msg.ptr3,
                            atoms.XdndActionCopy,
                            atoms.XdndActionMove,
                            atoms.XdndActionLink,
                            allowedEffects);
                        finishedEffect = resolved != MacDragDropEffects.None ? resolved : lastAcceptedEffect;
                    }
                    else
                    {
                        finishedEffect = lastAcceptedEffect;
                    }
                }
                else
                {
                    finishedEffect = lastAcceptedEffect;
                }
            }
            else
            {
                deferred ??= new List<X11Native.XEvent>(2);
                deferred.Add(ev);
            }
        }

        PutBackDeferredEvents(display, deferred);
        return found;
    }

    private static bool PumpOutboundSelectionRequests(
        IntPtr display,
        IntPtr sourceWindow,
        XdndAtoms atoms,
        MacDataObject dataObject,
        byte[]? cachedPngBytes,
        IntPtr[] offeredAtoms,
        List<OutboundIncrTransfer> activeIncrTransfers)
    {
        bool servedAny = false;
        List<X11Native.XEvent>? deferred = null;

        while (XCheckTypedEvent(display, X11Native.SelectionRequest, out X11Native.XEvent ev))
        {
            X11Native.XSelectionRequestEvent req = ev.SelectionRequestEvent;
            if (req.selection == atoms.XdndSelection && req.owner == sourceWindow)
            {
                if (HandleOutboundSelectionRequest(
                        display,
                        ref req,
                        atoms,
                        dataObject,
                        cachedPngBytes,
                        offeredAtoms,
                        activeIncrTransfers))
                {
                    servedAny = true;
                }
            }
            else
            {
                deferred ??= new List<X11Native.XEvent>(2);
                deferred.Add(ev);
            }
        }

        PutBackDeferredEvents(display, deferred);
        return servedAny;
    }

    private static bool HandleOutboundSelectionRequest(
        IntPtr display,
        ref X11Native.XSelectionRequestEvent request,
        XdndAtoms atoms,
        MacDataObject dataObject,
        byte[]? cachedPngBytes,
        IntPtr[] offeredAtoms,
        List<OutboundIncrTransfer> activeIncrTransfers)
    {
        var notify = new X11Native.XEvent();
        notify.SelectionEvent = new X11Native.XSelectionEvent
        {
            type = X11Native.SelectionNotify,
            display = request.display != IntPtr.Zero ? request.display : display,
            requestor = request.requestor,
            selection = request.selection,
            target = request.target,
            property = IntPtr.Zero,
            time = request.time
        };

        bool served = false;
        try
        {
            IntPtr targetProperty = request.property != IntPtr.Zero ? request.property : request.target;
            if (request.requestor != IntPtr.Zero && targetProperty != IntPtr.Zero)
            {
                if (atoms.Targets != IntPtr.Zero && request.target == atoms.Targets)
                {
                    var targets = new IntPtr[offeredAtoms.Length + 1];
                    targets[0] = atoms.Targets;
                    Array.Copy(offeredAtoms, 0, targets, 1, offeredAtoms.Length);
                    if (WriteAtomArrayProperty(display, request.requestor, targetProperty, targets))
                    {
                        notify.SelectionEvent.property = targetProperty;
                        served = true;
                    }
                }
                else
                {
                    byte[]? payload = ResolveOutboundPayloadBytesForAtom(
                        display,
                        request.target,
                        atoms,
                        dataObject,
                        cachedPngBytes);

                    if (payload != null)
                    {
                        if (ShouldUseIncrTransfer(payload.Length) && atoms.Incr != IntPtr.Zero)
                        {
                            if (BeginOutboundIncrTransfer(
                                    display,
                                    request.requestor,
                                    targetProperty,
                                    request.target,
                                    atoms.Incr,
                                    payload,
                                    activeIncrTransfers))
                            {
                                notify.SelectionEvent.property = targetProperty;
                                served = true;
                            }
                        }
                        else if (WriteBytesProperty(display, request.requestor, targetProperty, request.target, payload, 0, payload.Length))
                        {
                            notify.SelectionEvent.property = targetProperty;
                            served = true;
                        }
                    }
                }
            }
        }
        catch
        {
            notify.SelectionEvent.property = IntPtr.Zero;
            served = false;
        }

        if (request.requestor != IntPtr.Zero)
        {
            try
            {
                X11Native.XSendEvent(display, request.requestor, false, IntPtr.Zero, ref notify);
                X11Native.XFlush(display);
            }
            catch
            {
                // Ignore disconnected requestor windows.
            }
        }

        return served;
    }

    private static byte[]? ResolveOutboundPayloadBytesForAtom(
        IntPtr display,
        IntPtr targetAtom,
        XdndAtoms atoms,
        MacDataObject dataObject,
        byte[]? cachedPngBytes)
    {
        if (targetAtom == IntPtr.Zero)
            return null;

        if (targetAtom == atoms.TextUriList)
            return SerializeOutboundPayload(dataObject, MimeUriList, cachedPngBytes);
        if (targetAtom == atoms.ImagePng)
            return SerializeOutboundPayload(dataObject, MimeImagePng, cachedPngBytes);
        if (targetAtom == atoms.TextHtml)
            return SerializeOutboundPayload(dataObject, MimeTextHtml, cachedPngBytes);
        if (targetAtom == atoms.TextRtf)
            return SerializeOutboundPayload(dataObject, MimeTextRtf, cachedPngBytes);
        if (targetAtom == atoms.ApplicationRtf)
            return SerializeOutboundPayload(dataObject, MimeApplicationRtf, cachedPngBytes);
        if (targetAtom == atoms.TextPlainUtf8)
            return SerializeOutboundPayload(dataObject, MimeTextPlainUtf8, cachedPngBytes);
        if (targetAtom == atoms.Utf8String)
            return SerializeOutboundPayload(dataObject, MimeUtf8String, cachedPngBytes);
        if (targetAtom == atoms.TextPlain)
            return SerializeOutboundPayload(dataObject, MimeTextPlain, cachedPngBytes);
        if (targetAtom == atoms.StringAtom)
            return SerializeOutboundPayload(dataObject, MimeString, cachedPngBytes);

        string? dynamicMime = X11Native.TryGetAtomName(display, targetAtom);
        return !string.IsNullOrWhiteSpace(dynamicMime)
            ? SerializeOutboundPayload(dataObject, dynamicMime, cachedPngBytes)
            : null;
    }

    private static bool BeginOutboundIncrTransfer(
        IntPtr display,
        IntPtr requestor,
        IntPtr property,
        IntPtr typeAtom,
        IntPtr incrAtom,
        byte[] payload,
        List<OutboundIncrTransfer> activeIncrTransfers)
    {
        bool modifiedEventMask = false;
        IntPtr previousEventMask = IntPtr.Zero;

        try
        {
            if (X11Native.XGetWindowAttributes(display, requestor, out X11Native.XWindowAttributes attrs) != 0)
            {
                previousEventMask = attrs.your_event_mask;
                long currentMask = previousEventMask.ToInt64();
                if ((currentMask & X11Native.PropertyChangeMask) == 0)
                {
                    XSelectInput(display, requestor, LongToIntPtr(currentMask | X11Native.PropertyChangeMask));
                    modifiedEventMask = true;
                }
            }
            else
            {
                XSelectInput(display, requestor, new IntPtr(X11Native.PropertyChangeMask));
                modifiedEventMask = true;
            }

            IntPtr mem = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                Marshal.WriteIntPtr(mem, new IntPtr(payload.Length));
                X11Native.XChangeProperty(
                    display,
                    requestor,
                    property,
                    incrAtom,
                    32,
                    X11Native.PropModeReplace,
                    mem,
                    1);
            }
            finally
            {
                Marshal.FreeHGlobal(mem);
            }

            // Replace any stale INCR transfer on the same (requestor, property) pair.
            for (int i = activeIncrTransfers.Count - 1; i >= 0; i--)
            {
                if (activeIncrTransfers[i].Requestor == requestor && activeIncrTransfers[i].Property == property)
                {
                    RestoreIncrTransferEventMask(display, activeIncrTransfers[i]);
                    activeIncrTransfers.RemoveAt(i);
                }
            }

            activeIncrTransfers.Add(new OutboundIncrTransfer(
                requestor,
                property,
                typeAtom,
                payload,
                previousEventMask,
                modifiedEventMask));
            return true;
        }
        catch
        {
            if (modifiedEventMask)
            {
                try { XSelectInput(display, requestor, previousEventMask); } catch { }
            }

            return false;
        }
    }

    private static bool PumpOutboundIncrTransfers(IntPtr display, List<OutboundIncrTransfer> activeIncrTransfers)
    {
        if (activeIncrTransfers.Count == 0)
            return false;

        bool progressed = false;
        List<X11Native.XEvent>? deferred = null;

        while (XCheckTypedEvent(display, X11Native.PropertyNotify, out X11Native.XEvent ev))
        {
            X11Native.XPropertyEvent propEv = ev.PropertyEvent;
            OutboundIncrTransfer? match = null;
            for (int i = 0; i < activeIncrTransfers.Count; i++)
            {
                OutboundIncrTransfer candidate = activeIncrTransfers[i];
                if (candidate.Requestor == propEv.window && candidate.Property == propEv.atom)
                {
                    match = candidate;
                    break;
                }
            }

            if (match == null)
            {
                deferred ??= new List<X11Native.XEvent>(2);
                deferred.Add(ev);
                continue;
            }

            if (propEv.state != PropertyDelete)
                continue;

            progressed = true;

            if (match.TerminatorSent)
            {
                match.Completed = true;
                continue;
            }

            if (match.Offset < match.Payload.Length)
            {
                int chunkLen = Math.Min(IncrChunkSizeBytes, match.Payload.Length - match.Offset);
                if (WriteBytesProperty(
                        display,
                        match.Requestor,
                        match.Property,
                        match.TypeAtom,
                        match.Payload,
                        match.Offset,
                        chunkLen))
                {
                    match.Offset += chunkLen;
                    X11Native.XFlush(display);
                }
                else
                {
                    match.Completed = true;
                }
            }
            else
            {
                // Write 0-length terminator property per ICCCM 2.7.2.
                WriteBytesProperty(display, match.Requestor, match.Property, match.TypeAtom, Array.Empty<byte>(), 0, 0);
                X11Native.XFlush(display);
                match.TerminatorSent = true;
            }
        }

        for (int i = activeIncrTransfers.Count - 1; i >= 0; i--)
        {
            if (activeIncrTransfers[i].Completed)
            {
                RestoreIncrTransferEventMask(display, activeIncrTransfers[i]);
                activeIncrTransfers.RemoveAt(i);
            }
        }

        PutBackDeferredEvents(display, deferred);
        return progressed;
    }

    private static void CleanupOutboundIncrTransfers(IntPtr display, List<OutboundIncrTransfer> activeIncrTransfers)
    {
        for (int i = 0; i < activeIncrTransfers.Count; i++)
            RestoreIncrTransferEventMask(display, activeIncrTransfers[i]);

        activeIncrTransfers.Clear();
    }

    private static void RestoreIncrTransferEventMask(IntPtr display, OutboundIncrTransfer transfer)
    {
        if (!transfer.ModifiedEventMask)
            return;

        try
        {
            XSelectInput(display, transfer.Requestor, transfer.PreviousEventMask);
        }
        catch
        {
            // Ignore already-destroyed external windows.
        }
    }

    private static bool PumpOutboundSelectionClear(IntPtr display, IntPtr xdndSelectionAtom)
    {
        bool cleared = false;
        List<X11Native.XEvent>? deferred = null;

        while (XCheckTypedEvent(display, X11Native.SelectionClear, out X11Native.XEvent ev))
        {
            if (ev.SelectionClearEvent.selection == xdndSelectionAtom)
            {
                cleared = true;
            }
            else
            {
                deferred ??= new List<X11Native.XEvent>(2);
                deferred.Add(ev);
            }
        }

        PutBackDeferredEvents(display, deferred);
        return cleared;
    }

    private static IntPtr? RequestInboundSelectionProperty(
        IntPtr display,
        IntPtr targetWindow,
        IntPtr selectionAtom,
        IntPtr targetAtom,
        IntPtr transferPropertyAtom,
        IntPtr timestamp)
    {
        X11Native.XDeleteProperty(display, targetWindow, transferPropertyAtom);
        X11Native.XConvertSelection(
            display,
            selectionAtom,
            targetAtom,
            transferPropertyAtom,
            targetWindow,
            timestamp);
        X11Native.XFlush(display);

        List<X11Native.XEvent>? deferred = null;
        var timer = Stopwatch.StartNew();

        try
        {
            while (timer.ElapsedMilliseconds < InboundSelectionNotifyTimeoutMs)
            {
                while (X11Native.XCheckTypedWindowEvent(display, targetWindow, X11Native.SelectionNotify, out X11Native.XEvent ev))
                {
                    if (ev.SelectionEvent.selection == selectionAtom &&
                        (ev.SelectionEvent.target == targetAtom || ev.SelectionEvent.target == IntPtr.Zero))
                    {
                        return ev.SelectionEvent.property;
                    }

                    deferred ??= new List<X11Native.XEvent>(2);
                    deferred.Add(ev);
                }

                WaitBrieflyForX11Events(display);
            }

            return null;
        }
        finally
        {
            PutBackDeferredEvents(display, deferred);
        }
    }

    private static byte[]? ReadIncrPropertyChunks(
        IntPtr display,
        IntPtr targetWindow,
        IntPtr propertyAtom,
        int maxBytes,
        int chunkTimeoutMs,
        int totalTimeoutMs)
    {
        bool modifiedEventMask = false;
        IntPtr previousEventMask = IntPtr.Zero;
        List<X11Native.XEvent>? deferredPropertyEvents = null;

        try
        {
            if (X11Native.XGetWindowAttributes(display, targetWindow, out X11Native.XWindowAttributes attrs) != 0)
            {
                previousEventMask = attrs.your_event_mask;
                long currentMask = previousEventMask.ToInt64();
                if ((currentMask & X11Native.PropertyChangeMask) == 0)
                {
                    XSelectInput(display, targetWindow, LongToIntPtr(currentMask | X11Native.PropertyChangeMask));
                    modifiedEventMask = true;
                }
            }

            // ICCCM 2.7.2: deleting the INCR property initiates chunk delivery.
            X11Native.XDeleteProperty(display, targetWindow, propertyAtom);
            X11Native.XFlush(display);

            var chunks = new List<byte[]>(8);
            long totalBytes = 0;
            var totalTimer = Stopwatch.StartNew();
            var chunkTimer = Stopwatch.StartNew();

            while (totalTimer.ElapsedMilliseconds < totalTimeoutMs &&
                   chunkTimer.ElapsedMilliseconds < chunkTimeoutMs)
            {
                while (X11Native.XCheckTypedWindowEvent(display, targetWindow, X11Native.PropertyNotify, out X11Native.XEvent ev))
                {
                    X11Native.XPropertyEvent propEv = ev.PropertyEvent;
                    if (propEv.atom != propertyAtom)
                    {
                        deferredPropertyEvents ??= new List<X11Native.XEvent>(2);
                        deferredPropertyEvents.Add(ev);
                        continue;
                    }

                    if (propEv.state != PropertyNewValue)
                        continue;

                    chunkTimer.Restart();

                    int remainingCap = (int)Math.Min(int.MaxValue, Math.Max(0L, maxBytes - totalBytes));
                    if (!TryReadSingleIncrChunk(display, targetWindow, propertyAtom, remainingCap, out byte[]? chunk))
                        return null;

                    // 0-length chunk terminates the INCR transfer cleanly.
                    if (chunk == null || chunk.Length == 0)
                        return AssembleIncrChunks(chunks, maxBytes);

                    totalBytes += chunk.Length;
                    if (totalBytes > maxBytes)
                        return null;

                    chunks.Add(chunk);
                }

                WaitBrieflyForX11Events(display);
            }

            X11Native.XDeleteProperty(display, targetWindow, propertyAtom);
            X11Native.XFlush(display);
            return null;
        }
        finally
        {
            if (modifiedEventMask)
            {
                try
                {
                    XSelectInput(display, targetWindow, previousEventMask);
                    X11Native.XFlush(display);
                }
                catch
                {
                }
            }

            PutBackDeferredEvents(display, deferredPropertyEvents);
        }
    }

    private static bool TryReadSingleIncrChunk(
        IntPtr display,
        IntPtr targetWindow,
        IntPtr propertyAtom,
        int remainingMaxBytes,
        out byte[]? chunkBytes)
    {
        chunkBytes = null;
        long wordOffset = 0;
        long chunkTotal = 0;
        List<byte[]>? parts = null;

        try
        {
            while (true)
            {
                int status = X11Native.XGetWindowProperty(
                    display,
                    targetWindow,
                    propertyAtom,
                    LongToIntPtr(wordOffset),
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
                        {
                            chunkBytes = parts != null ? AssembleIncrChunks(parts, remainingMaxBytes) : Array.Empty<byte>();
                            return true;
                        }

                        return false;
                    }

                    if (actualFormat != 8 || propData == IntPtr.Zero)
                        return false;

                    if (chunkTotal + itemCount > remainingMaxBytes)
                        return false;

                    int len = (int)itemCount;
                    byte[] slice = new byte[len];
                    Marshal.Copy(propData, slice, 0, len);
                    chunkTotal += len;

                    if (parts == null && remainingBytes <= 0)
                    {
                        chunkBytes = slice;
                        return true;
                    }

                    parts ??= new List<byte[]>(2);
                    parts.Add(slice);

                    if (remainingBytes <= 0)
                    {
                        chunkBytes = AssembleIncrChunks(parts, remainingMaxBytes);
                        return true;
                    }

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
            // Acknowledge chunk receipt (or completion terminator) by deleting the property.
            X11Native.XDeleteProperty(display, targetWindow, propertyAtom);
            X11Native.XFlush(display);
        }
    }

    private static IntPtr ResolveRequestedActionAtom(uint stateMask, MacDragDropEffects allowedEffects, XdndAtoms atoms)
    {
        bool shift = (stateMask & X11Native.ShiftMask) != 0;
        bool ctrl = (stateMask & X11Native.ControlMask) != 0;
        bool alt = (stateMask & X11Native.Mod1Mask) != 0;

        if (((ctrl && shift) || alt) &&
            (allowedEffects & MacDragDropEffects.Link) != 0 &&
            atoms.XdndActionLink != IntPtr.Zero)
        {
            return atoms.XdndActionLink;
        }

        if (shift &&
            (allowedEffects & MacDragDropEffects.Move) != 0 &&
            atoms.XdndActionMove != IntPtr.Zero)
        {
            return atoms.XdndActionMove;
        }

        if (ctrl &&
            (allowedEffects & MacDragDropEffects.Copy) != 0 &&
            atoms.XdndActionCopy != IntPtr.Zero)
        {
            return atoms.XdndActionCopy;
        }

        if ((allowedEffects & MacDragDropEffects.Copy) != 0 && atoms.XdndActionCopy != IntPtr.Zero)
            return atoms.XdndActionCopy;
        if ((allowedEffects & MacDragDropEffects.Move) != 0 && atoms.XdndActionMove != IntPtr.Zero)
            return atoms.XdndActionMove;
        if ((allowedEffects & MacDragDropEffects.Link) != 0 && atoms.XdndActionLink != IntPtr.Zero)
            return atoms.XdndActionLink;

        return atoms.XdndActionCopy;
    }

    private static void ReleaseInputGrabs(IntPtr display, ref bool pointerGrabbed, ref bool keyboardGrabbed)
    {
        if (keyboardGrabbed)
        {
            keyboardGrabbed = false;
            try { XUngrabKeyboard(display, new IntPtr(X11Native.CurrentTime)); } catch { }
        }

        if (pointerGrabbed)
        {
            pointerGrabbed = false;
            try { X11Native.XUngrabPointer(display, new IntPtr(X11Native.CurrentTime)); } catch { }
        }

        try { X11Native.XFlush(display); } catch { }
    }

    private static bool WriteAtomArrayProperty(IntPtr display, IntPtr window, IntPtr property, IntPtr[] atoms)
    {
        if (atoms == null || atoms.Length == 0)
            return false;

        IntPtr mem = Marshal.AllocHGlobal(atoms.Length * IntPtr.Size);
        try
        {
            Marshal.Copy(atoms, 0, mem, atoms.Length);
            X11Native.XChangeProperty(
                display,
                window,
                property,
                new IntPtr(X11Native.XA_ATOM),
                32,
                X11Native.PropModeReplace,
                mem,
                atoms.Length);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(mem);
        }
    }

    private static bool WriteBytesProperty(
        IntPtr display,
        IntPtr window,
        IntPtr property,
        IntPtr typeAtom,
        byte[] buffer,
        int offset,
        int length)
    {
        IntPtr mem = IntPtr.Zero;
        try
        {
            if (length > 0)
            {
                mem = Marshal.AllocHGlobal(length);
                Marshal.Copy(buffer, offset, mem, length);
            }

            X11Native.XChangeProperty(
                display,
                window,
                property,
                typeAtom,
                8,
                X11Native.PropModeReplace,
                mem,
                length);
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (mem != IntPtr.Zero)
                Marshal.FreeHGlobal(mem);
        }
    }

    private static void PutBackDeferredEvents(IntPtr display, List<X11Native.XEvent>? deferredEvents)
    {
        if (deferredEvents == null || deferredEvents.Count == 0)
            return;

        // XPutBackEvent prepends to Xlib's queue; push in reverse order to preserve FIFO order.
        for (int i = deferredEvents.Count - 1; i >= 0; i--)
        {
            X11Native.XEvent ev = deferredEvents[i];
            XPutBackEvent(display, ref ev);
        }
    }

    private static void WaitBrieflyForX11Events(IntPtr display)
    {
        X11Native.XFlush(display);
        if (X11Native.XPending(display) == 0 && X11Native.TryWaitForDisplayEvent(display, EventPollWaitMs))
            return;

        Thread.Sleep(EventSleepFallbackMs);
    }

    private static IntPtr LongToIntPtr(long value) =>
        IntPtr.Size == 8 ? new IntPtr(value) : new IntPtr(unchecked((int)value));

    private static bool HasEncodableImagePayload(MacDataObject dataObject)
    {
        if (dataObject.Image != null)
            return true;

        byte[]? rawPng = dataObject.GetData<byte[]>(MacDataFormats.ImagePng);
        return rawPng != null && rawPng.Length > 0;
    }

    private static byte[]? ResolveImagePngBytes(MacDataObject dataObject)
    {
        if (dataObject.Image != null)
            return X11Clipboard.EncodeImageToPng(dataObject.Image);

        byte[]? rawPng = dataObject.GetData<byte[]>(MacDataFormats.ImagePng);
        if (rawPng != null && rawPng.Length > 0)
        {
            byte[] copy = new byte[rawPng.Length];
            Buffer.BlockCopy(rawPng, 0, copy, 0, rawPng.Length);
            return copy;
        }

        return null;
    }

    private static int GetTextMimePreferenceRank(string mime)
    {
        if (string.Equals(mime, MimeTextPlainUtf8, StringComparison.OrdinalIgnoreCase))
            return 0;
        if (string.Equals(mime, MimeUtf8String, StringComparison.OrdinalIgnoreCase))
            return 1;
        if (string.Equals(mime, MimeTextPlain, StringComparison.OrdinalIgnoreCase))
            return 2;
        if (string.Equals(mime, MimeString, StringComparison.OrdinalIgnoreCase))
            return 3;
        return int.MaxValue;
    }

    private static string DecodeUtf8Text(byte[] bytes)
    {
        if (bytes.Length == 0)
            return string.Empty;

        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).TrimEnd('\0');

        return Encoding.UTF8.GetString(bytes).TrimEnd('\0');
    }

    private static string DecodeHtmlPayload(byte[] bytes)
    {
        if (bytes.Length == 0)
            return string.Empty;

        // Handle UTF-16LE / UTF-16BE BOMs emitted by browsers (e.g. Firefox/Chromium) for text/html.
        if (bytes.Length >= 2)
        {
            if (bytes[0] == 0xFF && bytes[1] == 0xFE)
                return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2).TrimEnd('\0');
            if (bytes[0] == 0xFE && bytes[1] == 0xFF)
                return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2).TrimEnd('\0');
        }

        return DecodeUtf8Text(bytes);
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
