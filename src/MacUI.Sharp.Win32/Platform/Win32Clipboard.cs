using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows Win32 rich clipboard implementation (<see cref="IRichClipboard"/>) backed by
/// <c>user32.dll</c>, <c>kernel32.dll</c>, and <c>shell32.dll</c>, supporting Unicode text
/// (<c>CF_UNICODETEXT</c>), HTML (<c>HTML Format</c> / CF_HTML), RTF (<c>Rich Text Format</c>),
/// PNG and 32-bit DIB images (<c>PNG</c> + <c>CF_DIB</c>/<c>CF_DIBV5</c>), file drop lists
/// (<c>CF_HDROP</c>), and arbitrary registered custom clipboard formats, with bounded
/// <c>OpenClipboard</c> contention retry-with-backoff for transient locks (e.g. Windows Clipboard
/// History, Remote Desktop, or third-party clipboard managers) and an in-memory fallback
/// used exclusively on non-Windows hosts.
/// </summary>
public sealed class Win32Clipboard : IRichClipboard
{
    private const int DefaultOpenRetryAttempts = 6;
    private static readonly int[] OpenRetryBackoffMs = { 1, 2, 4, 8, 12 };
    private const int MaxClipboardPayloadBytes = 256 * 1024 * 1024;
    private const int MaxCachedCustomFormats = 256;
    private const string FallbackCustomFormatPrefix = "win32-clipboard-format:";

    private const uint CfDib = 8;
    private const uint CfHDrop = 15;
    private const uint CfDibV5 = 17;
    private const uint BiBitfields = 3;

    private static readonly object FormatInitLock = new();
    private static readonly Dictionary<string, uint> s_customFormats = new(StringComparer.OrdinalIgnoreCase);
    private static uint s_pngFormat;
    private static uint s_htmlFormat;
    private static uint s_rtfFormat;

    [StructLayout(LayoutKind.Sequential)]
    private struct DROPFILES
    {
        public uint pFiles;
        public Win32Native.POINT pt;
        public int fNC;
        public int fWide;
    }

    private readonly object _sync = new();
    private readonly IntPtr _ownerHwnd;
    private readonly InMemoryClipboard _fallback = new();

    /// <summary>
    /// Initializes a new <see cref="Win32Clipboard"/> not bound to a specific window handle.
    /// </summary>
    public Win32Clipboard()
        : this(IntPtr.Zero)
    {
    }

    /// <summary>
    /// Initializes a new <see cref="Win32Clipboard"/> associated with the specified Win32 window handle.
    /// </summary>
    public Win32Clipboard(IntPtr ownerHwnd)
    {
        _ownerHwnd = ownerHwnd;
    }

    /// <inheritdoc />
    public string? GetText()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return _fallback.GetText();

            try
            {
                if (!Win32Native.IsClipboardFormatAvailable(Win32Native.CF_UNICODETEXT))
                    return null;

                if (!TryOpenClipboardWithRetry())
                    return null;

                try
                {
                    return ReadUnicodeTextWhileOpen();
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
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
            if (!PlatformInfo.IsWindows)
            {
                _fallback.SetText(safeText);
                return;
            }

            try
            {
                if (!TryOpenClipboardWithRetry())
                    return;

                try
                {
                    if (!Win32Native.EmptyClipboard())
                        return;

                    TrySetUnicodeTextWhileOpen(safeText);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                // Transient Windows clipboard lock or IPC error; fail gracefully for this call only.
            }
        }
    }

    /// <inheritdoc />
    public bool ContainsText()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return _fallback.ContainsText();

            try
            {
                return Win32Native.IsClipboardFormatAvailable(Win32Native.CF_UNICODETEXT);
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
            if (!PlatformInfo.IsWindows)
                return _fallback.GetDataObject();

            try
            {
                if (!TryOpenClipboardWithRetry())
                    return null;

                try
                {
                    var data = new MacDataObject();

                    string? text = ReadUnicodeTextWhileOpen();
                    if (text != null)
                        data.Text = text;

                    string? html = ReadHtmlWhileOpen();
                    if (html != null)
                        data.Html = html;

                    string? rtf = ReadRtfWhileOpen();
                    if (rtf != null)
                        data.Rtf = rtf;

                    MacImageSource? image = ReadImageWhileOpen();
                    if (image != null)
                        data.Image = image;

                    IReadOnlyList<string>? files = ReadFilesWhileOpen();
                    if (files != null && files.Count > 0)
                        data.Files = files;

                    return data.IsEmpty ? null : data;
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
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

        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
            {
                _fallback.SetDataObject(data);
                return;
            }

            try
            {
                byte[]? htmlBytes = data.Html != null ? BuildCfHtmlPayload(data.Html) : null;
                byte[]? rtfBytes = data.Rtf != null ? BuildNullTerminatedUtf8(data.Rtf) : null;
                byte[]? pngBytes = null;
                byte[]? dibBytes = null;
                if (data.Image != null)
                    EncodeImageToPngAndDib(data.Image, out pngBytes, out dibBytes);

                byte[]? hdropBytes = data.Files != null && data.Files.Count > 0
                    ? BuildHDropPayload(data.Files)
                    : null;

                if (!TryOpenClipboardWithRetry())
                    return;

                try
                {
                    if (!Win32Native.EmptyClipboard())
                        return;

                    if (data.Text != null)
                        TrySetUnicodeTextWhileOpen(data.Text);

                    if (htmlBytes != null)
                    {
                        uint htmlFmt = GetHtmlClipboardFormat();
                        if (htmlFmt != 0)
                            TrySetClipboardBytesWhileOpen(htmlFmt, htmlBytes);
                    }

                    if (rtfBytes != null)
                    {
                        uint rtfFmt = GetRtfClipboardFormat();
                        if (rtfFmt != 0)
                            TrySetClipboardBytesWhileOpen(rtfFmt, rtfBytes);
                    }

                    if (pngBytes != null)
                    {
                        uint pngFmt = GetPngClipboardFormat();
                        if (pngFmt != 0)
                            TrySetClipboardBytesWhileOpen(pngFmt, pngBytes);
                    }

                    if (dibBytes != null)
                        TrySetClipboardBytesWhileOpen(CfDib, dibBytes);

                    if (hdropBytes != null)
                        TrySetClipboardBytesWhileOpen(CfHDrop, hdropBytes);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                // Transient Windows clipboard lock or IPC error; fail gracefully for this call only.
            }
        }
    }

    /// <inheritdoc />
    public MacImageSource? GetImage()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return _fallback.GetImage();

            try
            {
                if (!IsAnyImageFormatAvailable())
                    return null;

                if (!TryOpenClipboardWithRetry())
                    return null;

                try
                {
                    return ReadImageWhileOpen();
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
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

        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
            {
                _fallback.SetImage(image);
                return;
            }

            try
            {
                EncodeImageToPngAndDib(image, out byte[]? pngBytes, out byte[]? dibBytes);
                if (pngBytes == null && dibBytes == null)
                    return;

                if (!TryOpenClipboardWithRetry())
                    return;

                try
                {
                    if (!Win32Native.EmptyClipboard())
                        return;

                    if (pngBytes != null)
                    {
                        uint pngFmt = GetPngClipboardFormat();
                        if (pngFmt != 0)
                            TrySetClipboardBytesWhileOpen(pngFmt, pngBytes);
                    }

                    if (dibBytes != null)
                        TrySetClipboardBytesWhileOpen(CfDib, dibBytes);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                // Transient Windows clipboard lock or image encode error; fail gracefully.
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyList<string>? GetFiles()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return _fallback.GetFiles();

            try
            {
                if (!Win32Native.IsClipboardFormatAvailable(CfHDrop))
                    return null;

                if (!TryOpenClipboardWithRetry())
                    return null;

                try
                {
                    return ReadFilesWhileOpen();
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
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

        var normalized = new List<string>();
        foreach (string p in paths)
        {
            if (!string.IsNullOrWhiteSpace(p))
                normalized.Add(p);
        }

        if (normalized.Count == 0)
        {
            Clear();
            return;
        }

        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
            {
                _fallback.SetFiles(normalized);
                return;
            }

            try
            {
                byte[] hdropBytes = BuildHDropPayload(normalized);
                if (!TryOpenClipboardWithRetry())
                    return;

                try
                {
                    if (!Win32Native.EmptyClipboard())
                        return;

                    TrySetClipboardBytesWhileOpen(CfHDrop, hdropBytes);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                // Transient Windows clipboard lock or IPC error; fail gracefully.
            }
        }
    }

    /// <inheritdoc />
    public string? GetHtml()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return _fallback.GetHtml();

            try
            {
                uint htmlFmt = GetHtmlClipboardFormat();
                if (htmlFmt == 0 || !Win32Native.IsClipboardFormatAvailable(htmlFmt))
                    return null;

                if (!TryOpenClipboardWithRetry())
                    return null;

                try
                {
                    return ReadHtmlWhileOpen();
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Writes an HTML fragment to the clipboard as Windows <c>CF_HTML</c> (<c>"HTML Format"</c>)
    /// together with a <c>CF_UNICODETEXT</c> plain-text fallback in a single <c>OpenClipboard</c> session.
    /// Passing <see langword="null"/> for both parameters clears the clipboard.
    /// </summary>
    public void SetHtml(string? htmlFragment, string? plainTextFallback = null)
    {
        if (htmlFragment == null && plainTextFallback == null)
        {
            Clear();
            return;
        }

        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
            {
                if (htmlFragment == null)
                    _fallback.SetText(plainTextFallback!);
                else
                    _fallback.SetHtml(htmlFragment, plainTextFallback);
                return;
            }

            try
            {
                byte[]? cfHtmlBytes = htmlFragment != null ? BuildCfHtmlPayload(htmlFragment) : null;
                uint htmlFmt = cfHtmlBytes != null ? GetHtmlClipboardFormat() : 0;
                string? textToWrite = plainTextFallback ?? htmlFragment;

                if (!TryOpenClipboardWithRetry())
                    return;

                try
                {
                    if (!Win32Native.EmptyClipboard())
                        return;

                    if (cfHtmlBytes != null && htmlFmt != 0)
                        TrySetClipboardBytesWhileOpen(htmlFmt, cfHtmlBytes);

                    if (textToWrite != null)
                        TrySetUnicodeTextWhileOpen(textToWrite);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                // Transient Windows clipboard lock or IPC error; fail gracefully.
            }
        }
    }

    /// <summary>
    /// Reads Rich Text Format (<c>"Rich Text Format"</c>) content from the clipboard,
    /// or returns <see langword="null"/> if unavailable.
    /// </summary>
    public string? GetRtf()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return _fallback.GetDataObject()?.Rtf;

            try
            {
                uint rtfFmt = GetRtfClipboardFormat();
                if (rtfFmt == 0 || !Win32Native.IsClipboardFormatAvailable(rtfFmt))
                    return null;

                if (!TryOpenClipboardWithRetry())
                    return null;

                try
                {
                    return ReadRtfWhileOpen();
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Writes Rich Text Format (<c>"Rich Text Format"</c>) content to the clipboard, optionally
    /// alongside a <c>CF_UNICODETEXT</c> plain-text fallback in a single <c>OpenClipboard</c> session.
    /// Passing <see langword="null"/> for both parameters clears the clipboard.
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
            if (!PlatformInfo.IsWindows)
            {
                var data = new MacDataObject();
                if (rtf != null)
                    data.Rtf = rtf;
                if (plainTextFallback != null)
                    data.Text = plainTextFallback;
                _fallback.SetDataObject(data);
                return;
            }

            try
            {
                byte[]? rtfBytes = rtf != null ? BuildNullTerminatedUtf8(rtf) : null;
                uint rtfFmt = rtfBytes != null ? GetRtfClipboardFormat() : 0;

                if (!TryOpenClipboardWithRetry())
                    return;

                try
                {
                    if (!Win32Native.EmptyClipboard())
                        return;

                    if (rtfBytes != null && rtfFmt != 0)
                        TrySetClipboardBytesWhileOpen(rtfFmt, rtfBytes);

                    if (plainTextFallback != null)
                        TrySetUnicodeTextWhileOpen(plainTextFallback);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                // Transient Windows clipboard lock or IPC error; fail gracefully.
            }
        }
    }

    /// <summary>
    /// Reads raw <c>"PNG"</c> clipboard bytes from the clipboard, or returns <see langword="null"/> if unavailable.
    /// </summary>
    public byte[]? GetPngBytes()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return ReadFallbackPngBytesLocked();

            try
            {
                uint pngFmt = GetPngClipboardFormat();
                if (pngFmt == 0 || !Win32Native.IsClipboardFormatAvailable(pngFmt))
                    return null;

                if (!TryOpenClipboardWithRetry())
                    return null;

                try
                {
                    return TryReadClipboardBytesWhileOpen(pngFmt);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Writes raw <c>"PNG"</c> bytes directly to the clipboard.
    /// Passing <see langword="null"/> or an empty array clears the clipboard.
    /// </summary>
    public void SetPngBytes(byte[]? pngBytes)
    {
        if (pngBytes == null || pngBytes.Length == 0)
        {
            Clear();
            return;
        }

        if (pngBytes.Length > MaxClipboardPayloadBytes)
            return;

        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
            {
                byte[] copy = CloneBytes(pngBytes);
                var data = new MacDataObject();
                data.SetData(BuildFallbackFormatKey("PNG"), copy);
                if (HasPngSignature(copy))
                    data.Image = MacImageSource.FromBytes(copy, "clipboard.png");
                _fallback.SetDataObject(data);
                return;
            }

            try
            {
                uint pngFmt = GetPngClipboardFormat();
                if (pngFmt == 0)
                    return;

                if (!TryOpenClipboardWithRetry())
                    return;

                try
                {
                    if (!Win32Native.EmptyClipboard())
                        return;

                    TrySetClipboardBytesWhileOpen(pngFmt, pngBytes);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                // Transient Windows clipboard lock or IPC error; fail gracefully.
            }
        }
    }

    /// <summary>
    /// Reads raw bytes for a named registered Windows clipboard format,
    /// or returns <see langword="null"/> if unavailable or on invalid format names.
    /// </summary>
    public byte[]? GetCustomFormatBytes(string formatName)
    {
        if (string.IsNullOrWhiteSpace(formatName))
            return null;

        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return ReadFallbackCustomFormatBytesLocked(formatName);

            try
            {
                uint fmt = GetRegisteredClipboardFormat(formatName);
                if (fmt == 0 || !Win32Native.IsClipboardFormatAvailable(fmt))
                    return null;

                if (!TryOpenClipboardWithRetry())
                    return null;

                try
                {
                    return TryReadClipboardBytesWhileOpen(fmt);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                return null;
            }
        }
    }

    /// <summary>
    /// Writes raw bytes under a named registered Windows clipboard format.
    /// Passing <see langword="null"/> or an empty array clears the clipboard.
    /// </summary>
    public void SetCustomFormatBytes(string formatName, byte[]? data)
    {
        if (string.IsNullOrWhiteSpace(formatName))
            return;

        if (data == null || data.Length == 0)
        {
            Clear();
            return;
        }

        if (data.Length > MaxClipboardPayloadBytes)
            return;

        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
            {
                byte[] copy = CloneBytes(data);
                var obj = new MacDataObject();
                obj.SetData(BuildFallbackFormatKey(formatName), copy);

                if (string.Equals(formatName, "PNG", StringComparison.OrdinalIgnoreCase) && HasPngSignature(copy))
                {
                    obj.Image = MacImageSource.FromBytes(copy, "clipboard.png");
                }
                else if (string.Equals(formatName, "HTML Format", StringComparison.OrdinalIgnoreCase))
                {
                    string? parsedHtml = ParseCfHtmlPayload(copy);
                    if (parsedHtml != null)
                        obj.Html = parsedHtml;
                }
                else if (string.Equals(formatName, "Rich Text Format", StringComparison.OrdinalIgnoreCase))
                {
                    obj.Rtf = DecodeNullTerminatedUtf8(copy);
                }

                _fallback.SetDataObject(obj);
                return;
            }

            try
            {
                uint fmt = GetRegisteredClipboardFormat(formatName);
                if (fmt == 0)
                    return;

                if (!TryOpenClipboardWithRetry())
                    return;

                try
                {
                    if (!Win32Native.EmptyClipboard())
                        return;

                    TrySetClipboardBytesWhileOpen(fmt, data);
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                // Transient Windows clipboard lock or IPC error; fail gracefully.
            }
        }
    }

    /// <summary>
    /// Returns whether the clipboard currently contains Rich Text Format (<c>"Rich Text Format"</c>) data.
    /// </summary>
    public bool ContainsRtf()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
            {
                MacDataObject? data = _fallback.GetDataObject();
                return data != null &&
                       (data.Rtf != null || data.ContainsFormat(BuildFallbackFormatKey("Rich Text Format")));
            }

            try
            {
                uint rtfFmt = GetRtfClipboardFormat();
                return rtfFmt != 0 && Win32Native.IsClipboardFormatAvailable(rtfFmt);
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Returns whether the clipboard currently contains data for the specified registered custom format name.
    /// </summary>
    public bool ContainsCustomFormat(string formatName)
    {
        if (string.IsNullOrWhiteSpace(formatName))
            return false;

        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
            {
                MacDataObject? data = _fallback.GetDataObject();
                if (data == null)
                    return false;
                if (data.ContainsFormat(BuildFallbackFormatKey(formatName)))
                    return true;
                if (string.Equals(formatName, "PNG", StringComparison.OrdinalIgnoreCase))
                    return data.Image != null;
                if (string.Equals(formatName, "HTML Format", StringComparison.OrdinalIgnoreCase))
                    return data.Html != null;
                if (string.Equals(formatName, "Rich Text Format", StringComparison.OrdinalIgnoreCase))
                    return data.Rtf != null;
                return false;
            }

            try
            {
                uint fmt = GetRegisteredClipboardFormat(formatName);
                return fmt != 0 && Win32Native.IsClipboardFormatAvailable(fmt);
            }
            catch
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public bool ContainsImage()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return _fallback.ContainsImage();

            try
            {
                return IsAnyImageFormatAvailable();
            }
            catch
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public bool ContainsFiles()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return _fallback.ContainsFiles();

            try
            {
                return Win32Native.IsClipboardFormatAvailable(CfHDrop);
            }
            catch
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public bool ContainsHtml()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
                return _fallback.ContainsHtml();

            try
            {
                uint htmlFmt = GetHtmlClipboardFormat();
                return htmlFmt != 0 && Win32Native.IsClipboardFormatAvailable(htmlFmt);
            }
            catch
            {
                return false;
            }
        }
    }

    /// <inheritdoc />
    public void Clear()
    {
        lock (_sync)
        {
            if (!PlatformInfo.IsWindows)
            {
                _fallback.Clear();
                return;
            }

            try
            {
                if (!TryOpenClipboardWithRetry())
                    return;

                try
                {
                    Win32Native.EmptyClipboard();
                }
                finally
                {
                    Win32Native.CloseClipboard();
                }
            }
            catch
            {
                // Transient Windows clipboard lock or IPC error; fail gracefully for this call only.
            }
        }
    }

    /// <summary>
    /// Encodes an HTML fragment into the standard Windows <c>CF_HTML</c> (<c>Version:0.9</c>) UTF-8 clipboard format
    /// with 10-digit zero-padded byte offsets.
    /// </summary>
    public static byte[] BuildCfHtmlPayload(string? htmlFragment)
    {
        const string headerTemplate =
            "Version:0.9\r\n" +
            "StartHTML:0000000000\r\n" +
            "EndHTML:0000000000\r\n" +
            "StartFragment:0000000000\r\n" +
            "EndFragment:0000000000\r\n";

        const string htmlPrefix = "<html>\r\n<body>\r\n<!--StartFragment-->";
        const string htmlSuffix = "<!--EndFragment-->\r\n</body>\r\n</html>";

        byte[] prefixBytes = Encoding.UTF8.GetBytes(htmlPrefix);
        byte[] fragmentBytes = Encoding.UTF8.GetBytes(htmlFragment ?? string.Empty);
        byte[] suffixBytes = Encoding.UTF8.GetBytes(htmlSuffix);

        int headerByteLength = Encoding.UTF8.GetByteCount(headerTemplate);
        int startHtml = headerByteLength;
        int startFragment = startHtml + prefixBytes.Length;
        int endFragment = startFragment + fragmentBytes.Length;
        int endHtml = endFragment + suffixBytes.Length;

        string header = string.Format(
            CultureInfo.InvariantCulture,
            "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n",
            startHtml,
            endHtml,
            startFragment,
            endFragment);
        byte[] headerBytes = Encoding.UTF8.GetBytes(header);

        byte[] payload = new byte[headerBytes.Length + prefixBytes.Length + fragmentBytes.Length + suffixBytes.Length + 1];
        int offset = 0;
        Buffer.BlockCopy(headerBytes, 0, payload, offset, headerBytes.Length);
        offset += headerBytes.Length;
        Buffer.BlockCopy(prefixBytes, 0, payload, offset, prefixBytes.Length);
        offset += prefixBytes.Length;
        Buffer.BlockCopy(fragmentBytes, 0, payload, offset, fragmentBytes.Length);
        offset += fragmentBytes.Length;
        Buffer.BlockCopy(suffixBytes, 0, payload, offset, suffixBytes.Length);
        payload[payload.Length - 1] = 0;
        return payload;
    }

    /// <summary>
    /// Decodes a Windows <c>CF_HTML</c> UTF-8 payload, extracting the fragment bounded by
    /// <c>StartFragment</c>/<c>EndFragment</c> byte offsets or comment markers.
    /// </summary>
    public static string? ParseCfHtmlPayload(byte[]? rawBytes)
    {
        if (rawBytes == null || rawBytes.Length == 0)
            return null;

        int firstNul = Array.IndexOf(rawBytes, (byte)0);
        int effectiveLen = firstNul >= 0 ? firstNul : rawBytes.Length;

        if (effectiveLen == 0)
            return string.Empty;

        int startFragment = -1;
        int endFragment = -1;
        int startHtml = -1;
        int endHtml = -1;

        int headerScanLimit = Math.Min(effectiveLen, 2048);
        string headerSnippet = Encoding.UTF8.GetString(rawBytes, 0, headerScanLimit);
        int lineStart = 0;
        while (lineStart < headerSnippet.Length)
        {
            int lineEnd = headerSnippet.IndexOf('\n', lineStart);
            if (lineEnd < 0)
                lineEnd = headerSnippet.Length;

            string line = headerSnippet.Substring(lineStart, lineEnd - lineStart).Trim();
            lineStart = lineEnd + 1;

            if (line.Length == 0 || line[0] == '<')
                break;

            TryParseHeaderOffset(line, "StartFragment:", ref startFragment);
            TryParseHeaderOffset(line, "EndFragment:", ref endFragment);
            TryParseHeaderOffset(line, "StartHTML:", ref startHtml);
            TryParseHeaderOffset(line, "EndHTML:", ref endHtml);
        }

        if (startFragment >= 0 && endFragment >= startFragment && endFragment <= effectiveLen)
            return Encoding.UTF8.GetString(rawBytes, startFragment, endFragment - startFragment);

        string fullText = Encoding.UTF8.GetString(rawBytes, 0, effectiveLen);
        const string startMarker = "<!--StartFragment-->";
        const string endMarker = "<!--EndFragment-->";
        int markerStart = fullText.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        if (markerStart >= 0)
        {
            int contentStart = markerStart + startMarker.Length;
            int markerEnd = fullText.IndexOf(endMarker, contentStart, StringComparison.OrdinalIgnoreCase);
            if (markerEnd >= contentStart)
                return fullText.Substring(contentStart, markerEnd - contentStart);
        }

        if (startHtml >= 0 && endHtml >= startHtml && endHtml <= effectiveLen)
            return Encoding.UTF8.GetString(rawBytes, startHtml, endHtml - startHtml);

        return fullText;
    }

    private static void TryParseHeaderOffset(string line, string prefix, ref int target)
    {
        if (!line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return;

        string valuePart = line.Substring(prefix.Length).Trim();
        if (int.TryParse(valuePart, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) && parsed >= 0)
            target = parsed;
    }

    private static uint GetPngClipboardFormat()
    {
        if (!PlatformInfo.IsWindows)
            return 0;

        uint cached = Volatile.Read(ref s_pngFormat);
        if (cached != 0)
            return cached;

        lock (FormatInitLock)
        {
            cached = Volatile.Read(ref s_pngFormat);
            if (cached == 0)
            {
                cached = Win32Native.RegisterClipboardFormatW("PNG");
                if (cached != 0)
                    Volatile.Write(ref s_pngFormat, cached);
            }

            return cached;
        }
    }

    private static uint GetHtmlClipboardFormat()
    {
        if (!PlatformInfo.IsWindows)
            return 0;

        uint cached = Volatile.Read(ref s_htmlFormat);
        if (cached != 0)
            return cached;

        lock (FormatInitLock)
        {
            cached = Volatile.Read(ref s_htmlFormat);
            if (cached == 0)
            {
                cached = Win32Native.RegisterClipboardFormatW("HTML Format");
                if (cached != 0)
                    Volatile.Write(ref s_htmlFormat, cached);
            }

            return cached;
        }
    }

    private static uint GetRtfClipboardFormat()
    {
        if (!PlatformInfo.IsWindows)
            return 0;

        uint cached = Volatile.Read(ref s_rtfFormat);
        if (cached != 0)
            return cached;

        lock (FormatInitLock)
        {
            cached = Volatile.Read(ref s_rtfFormat);
            if (cached == 0)
            {
                cached = Win32Native.RegisterClipboardFormatW("Rich Text Format");
                if (cached != 0)
                    Volatile.Write(ref s_rtfFormat, cached);
            }

            return cached;
        }
    }

    private static uint GetRegisteredClipboardFormat(string formatName)
    {
        if (!PlatformInfo.IsWindows || string.IsNullOrWhiteSpace(formatName))
            return 0;

        if (string.Equals(formatName, "PNG", StringComparison.OrdinalIgnoreCase))
            return GetPngClipboardFormat();
        if (string.Equals(formatName, "HTML Format", StringComparison.OrdinalIgnoreCase))
            return GetHtmlClipboardFormat();
        if (string.Equals(formatName, "Rich Text Format", StringComparison.OrdinalIgnoreCase))
            return GetRtfClipboardFormat();

        lock (FormatInitLock)
        {
            if (s_customFormats.TryGetValue(formatName, out uint cached) && cached != 0)
                return cached;

            uint registered = Win32Native.RegisterClipboardFormatW(formatName);
            if (registered != 0 && s_customFormats.Count < MaxCachedCustomFormats)
                s_customFormats[formatName] = registered;

            return registered;
        }
    }

    private static string BuildFallbackFormatKey(string formatName) =>
        FallbackCustomFormatPrefix + formatName;

    private static byte[] CloneBytes(byte[] source)
    {
        byte[] copy = new byte[source.Length];
        Buffer.BlockCopy(source, 0, copy, 0, source.Length);
        return copy;
    }

    private static string DecodeNullTerminatedUtf8(byte[] raw)
    {
        int len = Array.IndexOf(raw, (byte)0);
        if (len < 0)
            len = raw.Length;

        return len == 0 ? string.Empty : Encoding.UTF8.GetString(raw, 0, len);
    }

    private byte[]? ReadFallbackPngBytesLocked()
    {
        MacDataObject? data = _fallback.GetDataObject();
        if (data == null)
            return null;

        byte[]? raw = data.GetData<byte[]>(BuildFallbackFormatKey("PNG"));
        if (raw != null && raw.Length > 0)
            return raw;

        return data.Image != null ? EncodeImageToPngOnly(data.Image) : null;
    }

    private byte[]? ReadFallbackCustomFormatBytesLocked(string formatName)
    {
        MacDataObject? data = _fallback.GetDataObject();
        if (data == null)
            return null;

        byte[]? raw = data.GetData<byte[]>(BuildFallbackFormatKey(formatName));
        if (raw != null && raw.Length > 0)
            return raw;

        if (string.Equals(formatName, "PNG", StringComparison.OrdinalIgnoreCase) && data.Image != null)
            return EncodeImageToPngOnly(data.Image);

        if (string.Equals(formatName, "HTML Format", StringComparison.OrdinalIgnoreCase) && data.Html != null)
            return BuildCfHtmlPayload(data.Html);

        if (string.Equals(formatName, "Rich Text Format", StringComparison.OrdinalIgnoreCase) && data.Rtf != null)
            return BuildNullTerminatedUtf8(data.Rtf);

        return null;
    }

    private static byte[]? EncodeImageToPngOnly(MacImageSource image)
    {
        if (image.IsEncoded && image.EncodedBytes != null && HasPngSignature(image.EncodedBytes))
            return CloneBytes(image.EncodedBytes);

        using SKBitmap? bitmap = DecodeMacImageToBitmap(image);
        if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
            return null;

        using SKImage skImage = SKImage.FromBitmap(bitmap);
        using SKData? encoded = skImage.Encode(SKEncodedImageFormat.Png, 100);
        return encoded != null && encoded.Size > 0 ? encoded.ToArray() : null;
    }

    private static bool IsAnyImageFormatAvailable()
    {
        uint pngFmt = GetPngClipboardFormat();
        return (pngFmt != 0 && Win32Native.IsClipboardFormatAvailable(pngFmt)) ||
               Win32Native.IsClipboardFormatAvailable(CfDib) ||
               Win32Native.IsClipboardFormatAvailable(CfDibV5);
    }

    private static string? ReadUnicodeTextWhileOpen()
    {
        if (!Win32Native.IsClipboardFormatAvailable(Win32Native.CF_UNICODETEXT))
            return null;

        IntPtr dataHandle = Win32Native.GetClipboardData(Win32Native.CF_UNICODETEXT);
        if (dataHandle == IntPtr.Zero)
            return null;

        IntPtr lockedPtr = Win32Native.GlobalLock(dataHandle);
        if (lockedPtr == IntPtr.Zero)
            return null;

        try
        {
            ulong sizeBytes = Win32Native.GlobalSize(dataHandle).ToUInt64();
            if (sizeBytes < sizeof(char))
                return string.Empty;

            int maxChars = (int)Math.Min((ulong)int.MaxValue, sizeBytes / sizeof(char));
            return ReadNullTerminatedUtf16(lockedPtr, maxChars);
        }
        finally
        {
            Win32Native.GlobalUnlock(dataHandle);
        }
    }

    private static string? ReadHtmlWhileOpen()
    {
        uint htmlFmt = GetHtmlClipboardFormat();
        byte[]? raw = TryReadClipboardBytesWhileOpen(htmlFmt);
        return raw != null ? ParseCfHtmlPayload(raw) : null;
    }

    private static string? ReadRtfWhileOpen()
    {
        uint rtfFmt = GetRtfClipboardFormat();
        byte[]? raw = TryReadClipboardBytesWhileOpen(rtfFmt);
        if (raw == null)
            return null;

        return DecodeNullTerminatedUtf8(raw);
    }

    private static MacImageSource? ReadImageWhileOpen()
    {
        uint pngFmt = GetPngClipboardFormat();
        byte[]? pngBytes = TryReadClipboardBytesWhileOpen(pngFmt);
        if (pngBytes != null && pngBytes.Length > 0)
        {
            try
            {
                using SKBitmap? verified = SKBitmap.Decode(pngBytes);
                if (verified != null && verified.Width > 0 && verified.Height > 0)
                    return MacImageSource.FromBytes(pngBytes, "clipboard.png");
            }
            catch
            {
                // Fall through to CF_DIB / CF_DIBV5.
            }
        }

        byte[]? dibBytes = TryReadClipboardBytesWhileOpen(CfDib);
        if (dibBytes != null)
        {
            MacImageSource? decoded = DecodeDibBytes(dibBytes);
            if (decoded != null)
                return decoded;
        }

        byte[]? dibV5Bytes = TryReadClipboardBytesWhileOpen(CfDibV5);
        if (dibV5Bytes != null)
        {
            MacImageSource? decoded = DecodeDibBytes(dibV5Bytes);
            if (decoded != null)
                return decoded;
        }

        return null;
    }

    private static IReadOnlyList<string>? ReadFilesWhileOpen()
    {
        if (!Win32Native.IsClipboardFormatAvailable(CfHDrop))
            return null;

        IntPtr hDrop = Win32Native.GetClipboardData(CfHDrop);
        if (hDrop == IntPtr.Zero)
            return null;

        // Do NOT call DragFinish(hDrop): clipboard memory is owned by the system clipboard.
        uint count = Win32Native.DragQueryFileW(hDrop, 0xFFFFFFFFu, null, 0);
        if (count == 0)
            return null;

        int safeCount = (int)Math.Min(count, 65536u);
        var files = new List<string>(safeCount);
        for (uint i = 0; i < (uint)safeCount; i++)
        {
            uint charLen = Win32Native.DragQueryFileW(hDrop, i, null, 0);
            if (charLen == 0 || charLen > 32768u)
                continue;

            char[] buffer = new char[charLen + 1];
            uint copied = Win32Native.DragQueryFileW(hDrop, i, buffer, (uint)buffer.Length);
            if (copied > 0)
            {
                string path = new string(buffer, 0, (int)copied);
                if (!string.IsNullOrWhiteSpace(path))
                    files.Add(path);
            }
        }

        return files.Count > 0 ? files : null;
    }

    private static byte[]? TryReadClipboardBytesWhileOpen(uint format)
    {
        if (format == 0 || !Win32Native.IsClipboardFormatAvailable(format))
            return null;

        IntPtr dataHandle = Win32Native.GetClipboardData(format);
        if (dataHandle == IntPtr.Zero)
            return null;

        IntPtr lockedPtr = Win32Native.GlobalLock(dataHandle);
        if (lockedPtr == IntPtr.Zero)
            return null;

        try
        {
            ulong sizeBytes = Win32Native.GlobalSize(dataHandle).ToUInt64();
            if (sizeBytes == 0 || sizeBytes > (ulong)MaxClipboardPayloadBytes)
                return null;

            int length = (int)sizeBytes;
            byte[] bytes = new byte[length];
            Marshal.Copy(lockedPtr, bytes, 0, length);
            return bytes;
        }
        finally
        {
            Win32Native.GlobalUnlock(dataHandle);
        }
    }

    private static bool TrySetUnicodeTextWhileOpen(string text)
    {
        int charCount = text.Length + 1;
        ulong byteCount = (ulong)charCount * sizeof(char);
        IntPtr hGlobal = Win32Native.GlobalAlloc(
            Win32Native.GMEM_MOVEABLE | Win32Native.GMEM_ZEROINIT,
            new UIntPtr(byteCount));
        if (hGlobal == IntPtr.Zero)
            return false;

        IntPtr lockedPtr = Win32Native.GlobalLock(hGlobal);
        if (lockedPtr == IntPtr.Zero)
        {
            Win32Native.GlobalFree(hGlobal);
            return false;
        }

        try
        {
            char[] buffer = new char[charCount];
            if (text.Length > 0)
                text.CopyTo(0, buffer, 0, text.Length);
            buffer[text.Length] = '\0';
            Marshal.Copy(buffer, 0, lockedPtr, charCount);
        }
        finally
        {
            Win32Native.GlobalUnlock(hGlobal);
        }

        if (Win32Native.SetClipboardData(Win32Native.CF_UNICODETEXT, hGlobal) == IntPtr.Zero)
        {
            // OS did not take ownership of hGlobal; free it to prevent native memory leaks.
            Win32Native.GlobalFree(hGlobal);
            return false;
        }

        return true;
    }

    private static bool TrySetClipboardBytesWhileOpen(uint format, byte[] data)
    {
        if (format == 0 || data.Length == 0)
            return false;

        IntPtr hGlobal = Win32Native.GlobalAlloc(
            Win32Native.GMEM_MOVEABLE | Win32Native.GMEM_ZEROINIT,
            new UIntPtr((ulong)data.Length));
        if (hGlobal == IntPtr.Zero)
            return false;

        IntPtr lockedPtr = Win32Native.GlobalLock(hGlobal);
        if (lockedPtr == IntPtr.Zero)
        {
            Win32Native.GlobalFree(hGlobal);
            return false;
        }

        try
        {
            Marshal.Copy(data, 0, lockedPtr, data.Length);
        }
        finally
        {
            Win32Native.GlobalUnlock(hGlobal);
        }

        if (Win32Native.SetClipboardData(format, hGlobal) == IntPtr.Zero)
        {
            Win32Native.GlobalFree(hGlobal);
            return false;
        }

        return true;
    }

    private static byte[] BuildNullTerminatedUtf8(string value)
    {
        int byteCount = Encoding.UTF8.GetByteCount(value);
        byte[] bytes = new byte[byteCount + 1];
        if (byteCount > 0)
            Encoding.UTF8.GetBytes(value, 0, value.Length, bytes, 0);
        bytes[byteCount] = 0;
        return bytes;
    }

    private static unsafe byte[] BuildHDropPayload(IReadOnlyList<string> paths)
    {
        int headerSize = Marshal.SizeOf<DROPFILES>();
        var sb = new StringBuilder();
        for (int i = 0; i < paths.Count; i++)
        {
            string path = paths[i];
            if (string.IsNullOrWhiteSpace(path))
                continue;

            sb.Append(path);
            sb.Append('\0');
        }

        sb.Append('\0');
        byte[] pathBytes = Encoding.Unicode.GetBytes(sb.ToString());
        byte[] payload = new byte[checked(headerSize + pathBytes.Length)];

        var header = new DROPFILES
        {
            pFiles = (uint)headerSize,
            pt = default,
            fNC = 0,
            fWide = 1
        };

        fixed (byte* dst = payload)
        {
            *(DROPFILES*)dst = header;
        }

        Buffer.BlockCopy(pathBytes, 0, payload, headerSize, pathBytes.Length);
        return payload;
    }

    private static void EncodeImageToPngAndDib(
        MacImageSource image,
        out byte[]? pngBytes,
        out byte[]? dibBytes)
    {
        pngBytes = null;
        dibBytes = null;

        if (image.IsEncoded && image.EncodedBytes != null && HasPngSignature(image.EncodedBytes))
            pngBytes = image.EncodedBytes;

        using SKBitmap? bitmap = DecodeMacImageToBitmap(image);
        if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
            return;

        if (pngBytes == null)
        {
            using SKImage skImage = SKImage.FromBitmap(bitmap);
            using SKData? encoded = skImage.Encode(SKEncodedImageFormat.Png, 100);
            if (encoded != null && encoded.Size > 0)
                pngBytes = encoded.ToArray();
        }

        dibBytes = BuildCfDibFromBitmap(bitmap);
    }

    private static bool HasPngSignature(byte[] bytes) =>
        bytes.Length >= 8 &&
        bytes[0] == 0x89 &&
        bytes[1] == 0x50 &&
        bytes[2] == 0x4E &&
        bytes[3] == 0x47 &&
        bytes[4] == 0x0D &&
        bytes[5] == 0x0A &&
        bytes[6] == 0x1A &&
        bytes[7] == 0x0A;

    private static SKBitmap? DecodeMacImageToBitmap(MacImageSource image)
    {
        if (image.IsRawBgra && image.BgraPixels != null && image.PixelWidth > 0 && image.PixelHeight > 0)
        {
            var info = new SKImageInfo(image.PixelWidth, image.PixelHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
            var bitmap = new SKBitmap(info);
            int expectedBytes = Math.Min(image.BgraPixels.Length, info.BytesSize);
            if (expectedBytes > 0)
                Marshal.Copy(image.BgraPixels, 0, bitmap.GetPixels(), expectedBytes);
            return bitmap;
        }

        if (image.IsEncoded && image.EncodedBytes != null && image.EncodedBytes.Length > 0)
            return SKBitmap.Decode(image.EncodedBytes);

        return null;
    }

    private static unsafe byte[]? BuildCfDibFromBitmap(SKBitmap bitmap)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        if (width <= 0 || height <= 0)
            return null;

        var premulInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(premulInfo);
        if (surface == null)
            return null;

        using (SKImage sourceImage = SKImage.FromBitmap(bitmap))
        {
            SKCanvas canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(sourceImage, 0f, 0f);
            canvas.Flush();
        }

        surface.Flush();

        int rowBytes = checked(width * 4);
        int pixelBytes = checked(rowBytes * height);
        byte[] topDownPixels = new byte[pixelBytes];

        var unpremulInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Unpremul);
        fixed (byte* pixelPtr = topDownPixels)
        {
            if (!surface.ReadPixels(unpremulInfo, (IntPtr)pixelPtr, rowBytes, 0, 0) &&
                !surface.ReadPixels(premulInfo, (IntPtr)pixelPtr, rowBytes, 0, 0))
            {
                return null;
            }
        }

        int headerSize = Marshal.SizeOf<Win32Native.BITMAPINFOHEADER>();
        byte[] dib = new byte[checked(headerSize + pixelBytes)];
        var header = new Win32Native.BITMAPINFOHEADER
        {
            biSize = (uint)headerSize,
            biWidth = width,
            biHeight = height, // Positive height = standard bottom-up CF_DIB for maximum Win32 app compatibility.
            biPlanes = 1,
            biBitCount = 32,
            biCompression = Win32Native.BI_RGB,
            biSizeImage = unchecked((uint)pixelBytes)
        };

        fixed (byte* dst = dib)
        {
            *(Win32Native.BITMAPINFOHEADER*)dst = header;
        }

        for (int y = 0; y < height; y++)
        {
            int srcOffset = y * rowBytes;
            int dstOffset = headerSize + (height - 1 - y) * rowBytes;
            Buffer.BlockCopy(topDownPixels, srcOffset, dib, dstOffset, rowBytes);
        }

        return dib;
    }

    private static unsafe MacImageSource? DecodeDibBytes(byte[] dibBytes)
    {
        if (dibBytes.Length < 16)
            return null;

        uint headerSize = ReadUInt32LE(dibBytes, 0);
        if (headerSize < 12 || headerSize > (uint)dibBytes.Length)
            return null;

        uint colorTableBytes = 0;
        if (headerSize == 12)
        {
            ushort bitCount = ReadUInt16LE(dibBytes, 10);
            if (bitCount <= 8)
                colorTableBytes = (1u << bitCount) * 3u;
        }
        else if (headerSize >= 40)
        {
            ushort bitCount = ReadUInt16LE(dibBytes, 14);
            uint compression = ReadUInt32LE(dibBytes, 16);
            uint clrUsed = ReadUInt32LE(dibBytes, 32);

            if (bitCount <= 8)
            {
                uint colorCount = clrUsed != 0 ? clrUsed : (1u << bitCount);
                colorTableBytes = colorCount * 4u;
            }
            else if (headerSize == 40 && compression == BiBitfields)
            {
                colorTableBytes = 12u + (clrUsed * 4u);
            }
            else if (clrUsed > 0)
            {
                colorTableBytes = clrUsed * 4u;
            }
        }

        long pixelOffset = 14L + headerSize + colorTableBytes;
        if (pixelOffset < 14L || pixelOffset > 14L + dibBytes.Length)
            pixelOffset = 14L + headerSize;

        byte[] bmpBytes = new byte[checked(14 + dibBytes.Length)];
        bmpBytes[0] = (byte)'B';
        bmpBytes[1] = (byte)'M';
        WriteUInt32LE(bmpBytes, 2, unchecked((uint)bmpBytes.Length));
        WriteUInt32LE(bmpBytes, 10, unchecked((uint)pixelOffset));
        Buffer.BlockCopy(dibBytes, 0, bmpBytes, 14, dibBytes.Length);

        using SKBitmap? decoded = SKBitmap.Decode(bmpBytes);
        if (decoded == null || decoded.Width <= 0 || decoded.Height <= 0)
            return null;

        int width = decoded.Width;
        int height = decoded.Height;
        var premulInfo = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using SKSurface? surface = SKSurface.Create(premulInfo);
        if (surface == null)
            return null;

        using (SKImage skImage = SKImage.FromBitmap(decoded))
        {
            SKCanvas canvas = surface.Canvas;
            canvas.Clear(SKColors.Transparent);
            canvas.DrawImage(skImage, 0f, 0f);
            canvas.Flush();
        }

        surface.Flush();

        int rowBytes = checked(width * 4);
        byte[] bgra = new byte[checked(rowBytes * height)];
        fixed (byte* dstPtr = bgra)
        {
            if (!surface.ReadPixels(premulInfo, (IntPtr)dstPtr, rowBytes, 0, 0))
                return null;
        }

        return MacImageSource.FromBgraPixels(width, height, bgra, "clipboard.dib");
    }

    private static ushort ReadUInt16LE(byte[] buffer, int offset) =>
        (ushort)(buffer[offset] | (buffer[offset + 1] << 8));

    private static uint ReadUInt32LE(byte[] buffer, int offset) =>
        (uint)(buffer[offset] |
               (buffer[offset + 1] << 8) |
               (buffer[offset + 2] << 16) |
               (buffer[offset + 3] << 24));

    private static void WriteUInt32LE(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value & 0xFF);
        buffer[offset + 1] = (byte)((value >> 8) & 0xFF);
        buffer[offset + 2] = (byte)((value >> 16) & 0xFF);
        buffer[offset + 3] = (byte)((value >> 24) & 0xFF);
    }

    private IntPtr ResolveOwnerHandle()
    {
        if (!PlatformInfo.IsWindows)
            return IntPtr.Zero;

        if (_ownerHwnd != IntPtr.Zero && Win32Native.IsWindow(_ownerHwnd))
            return _ownerHwnd;

        return IntPtr.Zero;
    }

    private bool TryOpenClipboardWithRetry(int maxAttempts = DefaultOpenRetryAttempts)
    {
        if (!PlatformInfo.IsWindows)
            return false;

        int attempts = maxAttempts < 1 ? 1 : maxAttempts;
        IntPtr owner = ResolveOwnerHandle();

        for (int attempt = 0; attempt < attempts; attempt++)
        {
            if (Win32Native.OpenClipboard(owner))
                return true;

            // If a previously valid HWND became invalid concurrently, retry unbound immediately.
            if (owner != IntPtr.Zero && !Win32Native.IsWindow(owner))
            {
                owner = IntPtr.Zero;
                if (Win32Native.OpenClipboard(IntPtr.Zero))
                    return true;
            }

            if (attempt + 1 < attempts)
            {
                int backoffIndex = attempt < OpenRetryBackoffMs.Length
                    ? attempt
                    : OpenRetryBackoffMs.Length - 1;
                Thread.Sleep(OpenRetryBackoffMs[backoffIndex]);
            }
        }

        return false;
    }

    private static unsafe string ReadNullTerminatedUtf16(IntPtr pointer, int maxChars)
    {
        char* chars = (char*)pointer.ToPointer();
        int length = 0;
        while (length < maxChars && chars[length] != '\0')
            length++;

        return length == 0 ? string.Empty : new string(chars, 0, length);
    }
}
