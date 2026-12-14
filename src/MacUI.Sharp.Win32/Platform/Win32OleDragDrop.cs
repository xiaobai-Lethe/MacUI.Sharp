using System.Collections.ObjectModel;
using System.Globalization;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using SkiaSharp;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Rich multi-format payload extracted from a Win32 OLE <c>IDataObject</c> during a drag-and-drop operation,
/// supporting <c>CF_HDROP</c> files, <c>CF_UNICODETEXT</c>, <c>"HTML Format"</c> (<c>CF_HTML</c>),
/// <c>"Rich Text Format"</c>, <c>"PNG"</c> / <c>CF_DIB</c> image bytes, and custom registered clipboard formats.
/// </summary>
public sealed class Win32OleDropData
{
    private static readonly IReadOnlyDictionary<string, byte[]> EmptyCustomFormats =
        new ReadOnlyDictionary<string, byte[]>(new Dictionary<string, byte[]>(0, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// Shared empty <see cref="Win32OleDropData"/> instance containing no files, text, markup, image, or custom formats.
    /// </summary>
    public static Win32OleDropData Empty { get; } = new();

    /// <summary>
    /// Initializes a new immutable <see cref="Win32OleDropData"/> payload snapshot.
    /// </summary>
    public Win32OleDropData(
        IReadOnlyList<string>? files = null,
        string? text = null,
        string? html = null,
        string? rtf = null,
        byte[]? imageBytes = null,
        string? imageFormat = null,
        IReadOnlyDictionary<string, byte[]>? customFormats = null)
    {
        if (files != null && files.Count > 0)
        {
            var normalizedFiles = new List<string>(files.Count);
            for (int i = 0; i < files.Count; i++)
            {
                string path = files[i];
                if (path != null && !string.IsNullOrWhiteSpace(path))
                    normalizedFiles.Add(path);
            }

            Files = normalizedFiles.Count > 0
                ? new ReadOnlyCollection<string>(normalizedFiles)
                : Array.Empty<string>();
        }
        else
        {
            Files = Array.Empty<string>();
        }

        Text = text;
        Html = html;
        Rtf = rtf;

        if (imageBytes != null && imageBytes.Length > 0)
        {
            byte[] imageCopy = new byte[imageBytes.Length];
            Buffer.BlockCopy(imageBytes, 0, imageCopy, 0, imageBytes.Length);
            ImageBytes = imageCopy;
            ImageFormat = imageFormat != null && !string.IsNullOrWhiteSpace(imageFormat)
                ? imageFormat
                : InferImageFormat(imageCopy);
        }
        else
        {
            ImageBytes = null;
            ImageFormat = null;
        }

        if (customFormats != null && customFormats.Count > 0)
        {
            var customCopy = new Dictionary<string, byte[]>(customFormats.Count, StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, byte[]> kvp in customFormats)
            {
                if (kvp.Key == null || string.IsNullOrWhiteSpace(kvp.Key) || kvp.Value == null)
                    continue;

                byte[] payloadCopy = new byte[kvp.Value.Length];
                if (kvp.Value.Length > 0)
                    Buffer.BlockCopy(kvp.Value, 0, payloadCopy, 0, kvp.Value.Length);
                customCopy[kvp.Key] = payloadCopy;
            }

            CustomFormats = customCopy.Count > 0
                ? new ReadOnlyDictionary<string, byte[]>(customCopy)
                : EmptyCustomFormats;
        }
        else
        {
            CustomFormats = EmptyCustomFormats;
        }
    }

    /// <summary>
    /// File paths extracted from <c>CF_HDROP</c> (empty when no files were dropped).
    /// </summary>
    public IReadOnlyList<string> Files { get; }

    /// <summary>
    /// Plain Unicode text extracted from <c>CF_UNICODETEXT</c>, or <c>null</c> if absent.
    /// </summary>
    public string? Text { get; }

    /// <summary>
    /// Decoded HTML fragment extracted from <c>"HTML Format"</c> (<c>CF_HTML</c>), or <c>null</c> if absent.
    /// </summary>
    public string? Html { get; }

    /// <summary>
    /// Rich Text Format document extracted from <c>"Rich Text Format"</c>, or <c>null</c> if absent.
    /// </summary>
    public string? Rtf { get; }

    /// <summary>
    /// Image payload bytes extracted from registered <c>"PNG"</c> or BMP-wrapped <c>CF_DIB</c>/<c>CF_DIBV5</c>,
    /// or <c>null</c> if absent.
    /// </summary>
    public byte[]? ImageBytes { get; }

    /// <summary>
    /// MIME media type describing <see cref="ImageBytes"/> (for example <c>"image/png"</c> or <c>"image/bmp"</c>),
    /// or <c>null</c> when no image payload is present.
    /// </summary>
    public string? ImageFormat { get; }

    /// <summary>
    /// Raw byte payloads extracted from custom registered Win32 OLE clipboard formats, keyed by format name.
    /// </summary>
    public IReadOnlyDictionary<string, byte[]> CustomFormats { get; }

    /// <summary>
    /// Returns <c>true</c> when no standard or custom payload formats are populated.
    /// </summary>
    public bool IsEmpty =>
        Files.Count == 0 &&
        Text == null &&
        Html == null &&
        Rtf == null &&
        (ImageBytes == null || ImageBytes.Length == 0) &&
        CustomFormats.Count == 0;

    /// <summary>
    /// Returns <c>true</c> when at least one <c>CF_HDROP</c> file path is present.
    /// </summary>
    public bool HasFiles => Files.Count > 0;

    /// <summary>
    /// Returns <c>true</c> when non-empty image bytes are present.
    /// </summary>
    public bool HasImage => ImageBytes != null && ImageBytes.Length > 0;

    /// <summary>
    /// Converts this Win32 OLE drop payload into a cross-platform <see cref="MacDataObject"/>.
    /// </summary>
    public MacDataObject ToMacDataObject()
    {
        var data = new MacDataObject();

        if (Files.Count > 0)
            data.Files = Files;

        if (Text != null)
            data.Text = Text;

        if (Html != null && Html.Length > 0)
            data.Html = Html;

        if (Rtf != null && Rtf.Length > 0)
            data.Rtf = Rtf;

        if (ImageBytes != null && ImageBytes.Length > 0)
        {
            string sourceName = string.Equals(ImageFormat, "image/bmp", StringComparison.OrdinalIgnoreCase)
                ? "ole-drop.bmp"
                : "ole-drop.png";
            data.Image = MacImageSource.FromBytes(ImageBytes, sourceName);
        }

        if (CustomFormats.Count > 0)
        {
            foreach (KeyValuePair<string, byte[]> kvp in CustomFormats)
            {
                byte[] copy = new byte[kvp.Value.Length];
                if (kvp.Value.Length > 0)
                    Buffer.BlockCopy(kvp.Value, 0, copy, 0, kvp.Value.Length);
                data.SetData(kvp.Key, copy);
            }
        }

        return data;
    }

    private static string InferImageFormat(byte[] bytes)
    {
        if (Win32OleDragDrop.HasPngSignature(bytes))
            return MacDataFormats.ImagePng;

        if (bytes.Length >= 2 && bytes[0] == (byte)'B' && bytes[1] == (byte)'M')
            return "image/bmp";

        return "application/octet-stream";
    }
}

/// <summary>
/// NativeAOT-safe (zero <c>[ComImport]</c>) Win32 OLE bidirectional drag-and-drop engine using
/// manual COM vtables for inbound <c>IDropTarget</c> (<c>RegisterDragDrop</c>) and outbound
/// <c>IDropSource</c> + <c>IDataObject</c> + <c>IEnumFORMATETC</c> (<c>DoDragDrop</c>).
/// Supports <c>CF_HDROP</c>, <c>CF_UNICODETEXT</c>, <c>"HTML Format"</c> (<c>CF_HTML</c>),
/// <c>"Rich Text Format"</c>, <c>"PNG"</c> / <c>CF_DIB</c>, and custom registered clipboard formats.
/// </summary>
public static class Win32OleDragDrop
{
    /// <summary>Registered Windows clipboard format name for <c>CF_HTML</c>.</summary>
    public const string HtmlClipboardFormatName = "HTML Format";

    /// <summary>Registered Windows clipboard format name for RTF documents.</summary>
    public const string RtfClipboardFormatName = "Rich Text Format";

    /// <summary>Registered Windows clipboard format name for PNG images.</summary>
    public const string PngClipboardFormatName = "PNG";

    internal static readonly Guid IidUnknown = new("00000000-0000-0000-C000-000000000046");
    internal static readonly Guid IidDataObject = new("0000010E-0000-0000-C000-000000000046");
    internal static readonly Guid IidEnumFormatEtc = new("00000103-0000-0000-C000-000000000046");
    internal static readonly Guid IidDropSource = new("00000121-0000-0000-C000-000000000046");
    internal static readonly Guid IidDropTarget = new("00000122-0000-0000-C000-000000000046");

    internal const int DataSSameFormatEtc = 0x00040130;
    internal const ushort CfDib = 8;
    internal const ushort CfDibV5 = 17;

    private const uint BiBitfields = 3;
    private const uint BiAlphaBitfields = 6;
    private const ushort MinRegisteredClipboardFormat = 0xC000;
    private const uint MaxDroppedFileCount = 4096;
    private const uint MaxPreviewFileCount = 64;
    private const int MaxPreviewTextChars = 1024;
    private const int MaxCfHtmlPayloadBytes = 16 * 1024 * 1024;
    private const int MaxCfHtmlHeaderScanBytes = 8192;
    private const int MaxRtfPayloadBytes = 16 * 1024 * 1024;
    private const int MaxImagePayloadBytes = 128 * 1024 * 1024;
    private const int MaxExplicitCustomPayloadBytes = 16 * 1024 * 1024;
    private const int MaxEnumeratedCustomPayloadBytes = 4 * 1024 * 1024;
    private const int MaxEnumeratedFormatsScan = 64;
    private const int MaxAutoDiscoveredCustomFormats = 16;

    [DllImport(Win32Native.User32, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClipboardFormatNameW(uint format, [Out] char[] lpszFormatName, int cchMaxCount);

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint UnknownReleaseDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DataObjectGetDataDelegate(
        IntPtr self,
        ref Win32Native.FORMATETC pformatetcIn,
        out Win32Native.STGMEDIUM pmedium);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DataObjectQueryGetDataDelegate(
        IntPtr self,
        ref Win32Native.FORMATETC pformatetc);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DataObjectEnumFormatEtcDelegate(
        IntPtr self,
        uint dwDirection,
        out IntPtr ppenumFormatEtc);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumFormatEtcNextDelegate(
        IntPtr self,
        uint celt,
        out Win32Native.FORMATETC rgelt,
        out uint pceltFetched);
#endif

    private static uint s_cfHtmlFormat;
    private static uint s_cfRtfFormat;
    private static uint s_cfPngFormat;

    private static readonly object CustomFormatLock = new();
    private static readonly Dictionary<string, ushort> s_formatNameToId = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> s_registeredCustomFormatNames = new(StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> IgnoredEnumeratedShellFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        HtmlClipboardFormatName,
        RtfClipboardFormatName,
        PngClipboardFormatName,
        "Shell IDList Array",
        "Shell Object Offsets",
        "Net Resource",
        "FileGroupDescriptor",
        "FileGroupDescriptorW",
        "FileContents",
        "FileName",
        "FileNameW",
        "FileNameMap",
        "FileNameMapW",
        "DragImageBits",
        "DragContext",
        "DragWindow",
        "DragSourceHelperFlags",
        "InShellDragLoop",
        "IsShowingLayered",
        "IsShowingText",
        "IsComputingImage",
        "ComputedDragImage",
        "UsingDefaultDragImage",
        "DisableDragText",
        "DropDescription",
        "Preferred DropEffect",
        "Performed DropEffect",
        "Logical Performed DropEffect",
        "Paste Succeeded",
        "TargetCLSID",
        "AsyncFlag",
        "UntrustedDragDrop",
        "Object Descriptor",
        "Link Source Descriptor",
        "Embed Source",
        "Embedded Object",
        "Link Source",
        "DataObject",
        "Ole Private Data",
        "EnterpriseDataProtectionId",
        "ZoneIdentifier",
        "UniformResourceLocator",
        "UniformResourceLocatorW"
    };

    internal static ushort GetHtmlClipboardFormat() =>
        GetCachedRegisteredFormat(ref s_cfHtmlFormat, HtmlClipboardFormatName);

    internal static ushort GetRtfClipboardFormat() =>
        GetCachedRegisteredFormat(ref s_cfRtfFormat, RtfClipboardFormatName);

    internal static ushort GetPngClipboardFormat() =>
        GetCachedRegisteredFormat(ref s_cfPngFormat, PngClipboardFormatName);

    /// <summary>
    /// Registers a custom Win32 clipboard / OLE drag-and-drop format name via <c>RegisterClipboardFormatW</c>
    /// and tracks it so inbound drops automatically probe and extract it into <see cref="Win32OleDropData.CustomFormats"/>.
    /// Returns <c>0</c> on non-Windows hosts or when <paramref name="formatName"/> is invalid.
    /// </summary>
    public static ushort RegisterCustomFormat(string formatName) =>
        GetOrRegisterClipboardFormat(formatName, trackAsCustom: true);

    /// <summary>
    /// Returns a snapshot of custom format names registered through <see cref="RegisterCustomFormat"/>.
    /// </summary>
    public static IReadOnlyCollection<string> GetRegisteredCustomFormats()
    {
        lock (CustomFormatLock)
        {
            if (s_registeredCustomFormatNames.Count == 0)
                return Array.Empty<string>();

            var copy = new string[s_registeredCustomFormatNames.Count];
            s_registeredCustomFormatNames.CopyTo(copy);
            return copy;
        }
    }

    internal static ushort GetOrRegisterClipboardFormat(string? formatName, bool trackAsCustom = false)
    {
        if (formatName == null || string.IsNullOrWhiteSpace(formatName))
            return 0;

        string trimmed = formatName.Trim();
        bool isBuiltInRich = IsBuiltInRichClipboardFormatName(trimmed);

        lock (CustomFormatLock)
        {
            if (trackAsCustom && !isBuiltInRich)
                s_registeredCustomFormatNames.Add(trimmed);

            if (s_formatNameToId.TryGetValue(trimmed, out ushort cached) && cached != 0)
                return cached;
        }

        if (!PlatformInfo.IsWindows)
            return 0;

        try
        {
            uint registered = Win32Native.RegisterClipboardFormatW(trimmed);
            if (registered == 0 || registered > ushort.MaxValue)
                return 0;

            ushort id = unchecked((ushort)registered);
            lock (CustomFormatLock)
            {
                s_formatNameToId[trimmed] = id;
                if (trackAsCustom && !isBuiltInRich)
                    s_registeredCustomFormatNames.Add(trimmed);
            }

            return id;
        }
        catch
        {
            return 0;
        }
    }

    internal static bool IsStandardMacDataFormat(string format) =>
        string.Equals(format, MacDataFormats.Text, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(format, MacDataFormats.Html, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(format, MacDataFormats.Rtf, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(format, MacDataFormats.ImagePng, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(format, MacDataFormats.Files, StringComparison.OrdinalIgnoreCase);

    private static bool IsBuiltInRichClipboardFormatName(string formatName) =>
        string.Equals(formatName, HtmlClipboardFormatName, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(formatName, RtfClipboardFormatName, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(formatName, PngClipboardFormatName, StringComparison.OrdinalIgnoreCase);

    private static ushort GetCachedRegisteredFormat(ref uint cacheField, string formatName)
    {
        uint cached = Volatile.Read(ref cacheField);
        if (cached != 0)
            return unchecked((ushort)cached);

        if (!PlatformInfo.IsWindows)
            return 0;

        try
        {
            uint registered = Win32Native.RegisterClipboardFormatW(formatName);
            if (registered != 0 && registered <= ushort.MaxValue)
                Volatile.Write(ref cacheField, registered);
            return registered <= ushort.MaxValue ? unchecked((ushort)registered) : (ushort)0;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>
    /// Registers a NativeAOT-safe manual COM <c>IDropTarget</c> on <paramref name="hwnd"/> that supports
    /// <c>CF_HDROP</c> file drops alongside rich OLE payloads (<c>CF_UNICODETEXT</c>, <c>"HTML Format"</c>,
    /// <c>"Rich Text Format"</c>, <c>"PNG"</c>/<c>CF_DIB</c>, and custom registered formats).
    /// Dispose the returned handle to revoke the drop target.
    /// </summary>
    public static IDisposable? TryRegisterDropTarget(
        IntPtr hwnd,
        Func<float>? dpiScaleProvider,
        Action<MacPoint, IReadOnlyList<string>>? onFilesDropped,
        Action<MacPoint, Win32OleDropData>? onRichDataDropped = null,
        IReadOnlyCollection<string>? customFormats = null)
    {
        return Win32OleDropTarget.TryCreateAndRegister(
            hwnd,
            dpiScaleProvider ?? (() => 1f),
            onFilesDropped,
            out Win32OleDropTarget? target,
            onRichDataDropped,
            customFormats)
            ? target
            : null;
    }

    internal static MacDragDropEffects FromOleEffects(uint oleEffects)
    {
        MacDragDropEffects effects = MacDragDropEffects.None;
        if ((oleEffects & Win32Native.DROPEFFECT_COPY) != 0)
            effects |= MacDragDropEffects.Copy;
        if ((oleEffects & Win32Native.DROPEFFECT_MOVE) != 0)
            effects |= MacDragDropEffects.Move;
        if ((oleEffects & Win32Native.DROPEFFECT_LINK) != 0)
            effects |= MacDragDropEffects.Link;
        return effects;
    }

    internal static uint ToOleEffects(MacDragDropEffects effects)
    {
        uint ole = Win32Native.DROPEFFECT_NONE;
        if ((effects & MacDragDropEffects.Copy) != 0)
            ole |= Win32Native.DROPEFFECT_COPY;
        if ((effects & MacDragDropEffects.Move) != 0)
            ole |= Win32Native.DROPEFFECT_MOVE;
        if ((effects & MacDragDropEffects.Link) != 0)
            ole |= Win32Native.DROPEFFECT_LINK;
        return ole;
    }

    internal static MacKeyModifiers ExtractKeyModifiers(uint grfKeyState)
    {
        MacKeyModifiers modifiers = MacKeyModifiers.None;
        if ((grfKeyState & Win32Native.MK_SHIFT) != 0)
            modifiers |= MacKeyModifiers.Shift;
        if ((grfKeyState & Win32Native.MK_CONTROL) != 0)
            modifiers |= MacKeyModifiers.Control;
        if ((grfKeyState & Win32Native.MK_ALT) != 0)
            modifiers |= MacKeyModifiers.Alt;
        if ((Win32Native.GetKeyState(Win32Native.VK_LWIN) & 0x8000) != 0 ||
            (Win32Native.GetKeyState(Win32Native.VK_RWIN) & 0x8000) != 0)
        {
            modifiers |= MacKeyModifiers.Meta;
        }
        return modifiers;
    }

    /// <summary>
    /// Performs a non-blocking <c>IDataObject::QueryGetData</c> probe for <c>IDropTarget::DragEnter</c>
    /// and extracts only lightweight bounded preview data for confirmed formats (deferring full payloads
    /// and expensive <c>CF_HTML</c>/<c>RTF</c>/<c>PNG</c>/<c>CF_DIB</c>/custom materialization until <c>Drop</c>).
    /// </summary>
    internal static MacDataObject ExtractPreviewDataObject(
        IntPtr pDataObj,
        IReadOnlyCollection<string>? customFormats = null)
    {
        var data = new MacDataObject();
        if (pDataObj == IntPtr.Zero || !PlatformInfo.IsWindows)
            return data;

        try
        {
            // 1. CF_HDROP file list: probe non-blockingly first, then read bounded preview paths.
            if (TryQueryHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_HDROP), out bool hDropNotImpl) || hDropNotImpl)
            {
                bool populated = false;
                if (TryGetHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_HDROP), out Win32Native.STGMEDIUM dropMedium))
                {
                    try
                    {
                        IReadOnlyList<string>? files = ReadHDropFiles(dropMedium.unionmember, MaxPreviewFileCount);
                        if (files != null && files.Count > 0)
                        {
                            data.Files = files;
                            populated = true;
                        }
                    }
                    finally
                    {
                        Win32Native.ReleaseStgMedium(ref dropMedium);
                    }
                }

                if (!populated && !hDropNotImpl)
                    data.SetData(MacDataFormats.Files, Array.Empty<string>());
            }

            // 2. CF_UNICODETEXT plain text: probe non-blockingly first, then read bounded preview snippet.
            if (TryQueryHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_UNICODETEXT), out bool textNotImpl) || textNotImpl)
            {
                bool populated = false;
                if (TryGetHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_UNICODETEXT), out Win32Native.STGMEDIUM textMedium))
                {
                    try
                    {
                        string? text = ReadUnicodeTextFromHGlobal(textMedium.unionmember, MaxPreviewTextChars);
                        if (text != null)
                        {
                            data.Text = text;
                            populated = true;
                        }
                    }
                    finally
                    {
                        Win32Native.ReleaseStgMedium(ref textMedium);
                    }
                }

                if (!populated && !textNotImpl)
                    data.Text = string.Empty;
            }

            // 3. "HTML Format" (CF_HTML): probe format availability only during DragEnter and defer
            // full GetData extraction until Drop to avoid expensive rich-HTML synthesis while hovering.
            ushort cfHtml = GetHtmlClipboardFormat();
            if (cfHtml != 0 && TryQueryHGlobal(pDataObj, cfHtml, out _))
            {
                data.SetData(MacDataFormats.Html, string.Empty);
            }

            // 4. "Rich Text Format" (RTF): non-blocking probe only during DragEnter.
            ushort cfRtf = GetRtfClipboardFormat();
            if (cfRtf != 0 && TryQueryHGlobal(pDataObj, cfRtf, out _))
            {
                data.SetData(MacDataFormats.Rtf, string.Empty);
            }

            // 5. Image formats ("PNG", CF_DIB, CF_DIBV5): non-blocking probe only during DragEnter.
            ushort cfPng = GetPngClipboardFormat();
            if ((cfPng != 0 && TryQueryHGlobal(pDataObj, cfPng, out _)) ||
                TryQueryHGlobal(pDataObj, CfDib, out _) ||
                TryQueryHGlobal(pDataObj, CfDibV5, out _))
            {
                data.SetData(MacDataFormats.ImagePng, Array.Empty<byte>());
            }

            // 6. Explicitly requested or registered custom formats: non-blocking probe only during DragEnter.
            List<string>? probeCustomNames = CollectExplicitCustomFormatNames(customFormats);
            if (probeCustomNames != null)
            {
                for (int i = 0; i < probeCustomNames.Count; i++)
                {
                    string formatName = probeCustomNames[i];
                    ushort cfCustom = GetOrRegisterClipboardFormat(formatName);
                    if (cfCustom != 0 && TryQueryHGlobal(pDataObj, cfCustom, out _))
                        data.SetData(formatName, Array.Empty<byte>());
                }
            }
        }
        catch
        {
            // Ignore malformed external IDataObject implementations gracefully.
        }

        return data;
    }

    /// <summary>
    /// Extracts all supported rich OLE formats (<c>CF_HDROP</c>, <c>CF_UNICODETEXT</c>, <c>"HTML Format"</c>,
    /// <c>"Rich Text Format"</c>, <c>"PNG"</c>/<c>CF_DIB</c>/<c>CF_DIBV5</c>, and custom registered formats)
    /// from an OLE <c>IDataObject</c> COM pointer using <c>QueryGetData</c>, <c>GetData</c> (<c>TYMED_HGLOBAL</c>),
    /// <c>GlobalLock</c>/<c>GlobalUnlock</c>, and <c>ReleaseStgMedium</c>.
    /// </summary>
    public static Win32OleDropData ExtractDropData(
        IntPtr pDataObj,
        IReadOnlyCollection<string>? customFormats = null)
    {
        if (pDataObj == IntPtr.Zero || !PlatformInfo.IsWindows)
            return Win32OleDropData.Empty;

        IReadOnlyList<string>? files = null;
        string? text = null;
        string? html = null;
        string? rtf = null;
        byte[]? imageBytes = null;
        string? imageFormat = null;
        Dictionary<string, byte[]>? customPayloads = null;

        try
        {
            // 1. CF_HDROP file list
            if ((TryQueryHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_HDROP), out bool hDropNotImpl) || hDropNotImpl) &&
                TryGetHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_HDROP), out Win32Native.STGMEDIUM dropMedium))
            {
                try
                {
                    IReadOnlyList<string>? extractedFiles = ReadHDropFiles(dropMedium.unionmember, MaxDroppedFileCount);
                    if (extractedFiles != null && extractedFiles.Count > 0)
                        files = extractedFiles;
                }
                finally
                {
                    Win32Native.ReleaseStgMedium(ref dropMedium);
                }
            }

            // 2. CF_UNICODETEXT plain text
            if ((TryQueryHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_UNICODETEXT), out bool textNotImpl) || textNotImpl) &&
                TryGetHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_UNICODETEXT), out Win32Native.STGMEDIUM textMedium))
            {
                try
                {
                    text = ReadUnicodeTextFromHGlobal(textMedium.unionmember);
                }
                finally
                {
                    Win32Native.ReleaseStgMedium(ref textMedium);
                }
            }

            // 3. Registered "HTML Format" (CF_HTML)
            ushort cfHtml = GetHtmlClipboardFormat();
            if (cfHtml != 0 &&
                (TryQueryHGlobal(pDataObj, cfHtml, out bool htmlNotImpl) || htmlNotImpl) &&
                TryGetHGlobal(pDataObj, cfHtml, out Win32Native.STGMEDIUM htmlMedium))
            {
                try
                {
                    html = ReadCfHtmlFromHGlobal(htmlMedium.unionmember);
                }
                finally
                {
                    Win32Native.ReleaseStgMedium(ref htmlMedium);
                }
            }

            // 4. Registered "Rich Text Format" (RTF)
            ushort cfRtf = GetRtfClipboardFormat();
            if (cfRtf != 0 &&
                (TryQueryHGlobal(pDataObj, cfRtf, out bool rtfNotImpl) || rtfNotImpl) &&
                TryGetHGlobal(pDataObj, cfRtf, out Win32Native.STGMEDIUM rtfMedium))
            {
                try
                {
                    rtf = ReadRtfFromHGlobal(rtfMedium.unionmember);
                }
                finally
                {
                    Win32Native.ReleaseStgMedium(ref rtfMedium);
                }
            }

            // 5. Image payload: prefer registered "PNG", falling back to CF_DIB (8) / CF_DIBV5 (17) wrapped as BMP
            TryExtractImagePayload(pDataObj, out imageBytes, out imageFormat);

            // 6. Custom registered formats (explicitly requested, globally registered, and safe auto-discovered)
            customPayloads = ExtractCustomFormats(pDataObj, customFormats);
        }
        catch
        {
            // Ignore malformed external IDataObject implementations gracefully.
        }

        if (files == null &&
            text == null &&
            html == null &&
            rtf == null &&
            imageBytes == null &&
            (customPayloads == null || customPayloads.Count == 0))
        {
            return Win32OleDropData.Empty;
        }

        return new Win32OleDropData(files, text, html, rtf, imageBytes, imageFormat, customPayloads);
    }

    internal static MacDataObject ExtractDataObject(
        IntPtr pDataObj,
        IReadOnlyCollection<string>? customFormats = null) =>
        ExtractDropData(pDataObj, customFormats).ToMacDataObject();

    internal static MacDragDropEffects StartOsDrag(MacDataObject data, MacDragDropEffects allowedEffects)
    {
        if (!PlatformInfo.IsWindows || data == null || data.IsEmpty || allowedEffects == MacDragDropEffects.None)
            return MacDragDropEffects.None;

        uint oleAllowed = ToOleEffects(allowedEffects);
        if (oleAllowed == Win32Native.DROPEFFECT_NONE)
            return MacDragDropEffects.None;

        bool oleInitializedHere = false;
        try
        {
            int oleHr = Win32Native.OleInitialize(IntPtr.Zero);
            if (oleHr == Win32Native.RPC_E_CHANGED_MODE)
                return MacDragDropEffects.None;
            oleInitializedHere = oleHr == Win32Native.S_OK || oleHr == Win32Native.S_FALSE;

            var dataObject = new Win32OleDataObject(data);
            var dropSource = new Win32OleDropSource();
            try
            {
                int hr = Win32Native.DoDragDrop(
                    dataObject.ComPointer,
                    dropSource.ComPointer,
                    oleAllowed,
                    out uint finalEffect);

                if (hr == Win32Native.DRAGDROP_S_DROP)
                    return FromOleEffects(finalEffect);

                return MacDragDropEffects.None;
            }
            finally
            {
                dropSource.ReleaseOwnerRef();
                dataObject.ReleaseOwnerRef();
            }
        }
        catch
        {
            return MacDragDropEffects.None;
        }
        finally
        {
            if (oleInitializedHere)
            {
                try
                {
                    Win32Native.OleUninitialize();
                }
                catch
                {
                    // Ignore OLE teardown errors.
                }
            }
        }
    }

    private static bool TryQueryHGlobal(
        IntPtr pDataObj,
        ushort cfFormat,
        out bool queryNotImplemented)
    {
        queryNotImplemented = false;
        try
        {
            var format = new Win32Native.FORMATETC
            {
                cfFormat = cfFormat,
                ptd = IntPtr.Zero,
                dwAspect = Win32Native.DVASPECT_CONTENT,
                lindex = -1,
                tymed = Win32Native.TYMED_HGLOBAL
            };

            int hr = InvokeDataObjectQueryGetData(pDataObj, format);
            if (hr == Win32Native.S_OK)
                return true;

            if (hr == Win32Native.E_NOTIMPL)
                queryNotImplemented = true;
        }
        catch
        {
            // Ignore format query errors from external COM drag sources.
        }

        return false;
    }

    private static bool TryGetHGlobal(
        IntPtr pDataObj,
        ushort cfFormat,
        out Win32Native.STGMEDIUM medium,
        int lindex = -1)
    {
        medium = default;
        try
        {
            var format = new Win32Native.FORMATETC
            {
                cfFormat = cfFormat,
                ptd = IntPtr.Zero,
                dwAspect = Win32Native.DVASPECT_CONTENT,
                lindex = lindex,
                tymed = Win32Native.TYMED_HGLOBAL
            };

            int hr = InvokeDataObjectGetData(pDataObj, format, out medium);
            if (hr == Win32Native.S_OK &&
                medium.tymed == Win32Native.TYMED_HGLOBAL &&
                medium.unionmember != IntPtr.Zero)
            {
                return true;
            }

            if (hr == Win32Native.S_OK && medium.tymed != Win32Native.TYMED_NULL)
                Win32Native.ReleaseStgMedium(ref medium);
        }
        catch
        {
            // Ignore format query errors from external COM drag sources.
        }

        medium = default;
        return false;
    }

    private static IReadOnlyList<string>? ReadHDropFiles(IntPtr hDrop, uint maxFiles = MaxDroppedFileCount)
    {
        if (hDrop == IntPtr.Zero || maxFiles == 0)
            return null;

        uint fileCount = Win32Native.DragQueryFileW(hDrop, 0xFFFFFFFFu, null, 0);
        if (fileCount == 0)
            return null;

        uint safeCount = Math.Min(fileCount, maxFiles);
        var files = new List<string>((int)safeCount);
        for (uint i = 0; i < safeCount; i++)
        {
            uint charLen = Win32Native.DragQueryFileW(hDrop, i, null, 0);
            if (charLen == 0)
                continue;

            char[] buffer = new char[charLen + 1];
            uint copied = Win32Native.DragQueryFileW(hDrop, i, buffer, (uint)buffer.Length);
            if (copied > 0)
                files.Add(new string(buffer, 0, (int)copied));
        }

        return files.Count > 0 ? files : null;
    }

    private static unsafe string? ReadUnicodeTextFromHGlobal(IntPtr hGlobal, int maxCharsLimit = int.MaxValue)
    {
        if (hGlobal == IntPtr.Zero || maxCharsLimit <= 0)
            return null;

        IntPtr lockedPtr = Win32Native.GlobalLock(hGlobal);
        if (lockedPtr == IntPtr.Zero)
            return null;

        try
        {
            ulong sizeBytes = Win32Native.GlobalSize(hGlobal).ToUInt64();
            if (sizeBytes < sizeof(char))
                return string.Empty;

            int maxChars = (int)Math.Min((ulong)maxCharsLimit, sizeBytes / sizeof(char));
            char* chars = (char*)lockedPtr.ToPointer();
            int len = 0;
            while (len < maxChars && chars[len] != '\0')
                len++;

            return len == 0 ? string.Empty : new string(chars, 0, len);
        }
        finally
        {
            Win32Native.GlobalUnlock(hGlobal);
        }
    }

    private static byte[]? ReadBytesFromHGlobal(IntPtr hGlobal, int maxBytes)
    {
        if (hGlobal == IntPtr.Zero || maxBytes <= 0)
            return null;

        IntPtr lockedPtr = Win32Native.GlobalLock(hGlobal);
        if (lockedPtr == IntPtr.Zero)
            return null;

        try
        {
            ulong sizeBytes = Win32Native.GlobalSize(hGlobal).ToUInt64();
            if (sizeBytes == 0 || sizeBytes > (ulong)maxBytes)
                return null;

            int len = (int)sizeBytes;
            byte[] bytes = new byte[len];
            Marshal.Copy(lockedPtr, bytes, 0, len);
            return bytes;
        }
        finally
        {
            Win32Native.GlobalUnlock(hGlobal);
        }
    }

    private static string? ReadCfHtmlFromHGlobal(IntPtr hGlobal)
    {
        byte[]? bytes = ReadBytesFromHGlobal(hGlobal, MaxCfHtmlPayloadBytes);
        return bytes != null ? ParseCfHtmlFragment(bytes) : null;
    }

    private static string? ReadRtfFromHGlobal(IntPtr hGlobal)
    {
        byte[]? bytes = ReadBytesFromHGlobal(hGlobal, MaxRtfPayloadBytes);
        if (bytes == null || bytes.Length == 0)
            return null;

        int nullIndex = Array.IndexOf(bytes, (byte)0);
        int actualLen = nullIndex >= 0 ? nullIndex : bytes.Length;
        if (actualLen <= 0)
            return null;

        return Encoding.UTF8.GetString(bytes, 0, actualLen);
    }

    private static void TryExtractImagePayload(
        IntPtr pDataObj,
        out byte[]? imageBytes,
        out string? imageFormat)
    {
        imageBytes = null;
        imageFormat = null;

        // 1. Registered "PNG" format
        ushort cfPng = GetPngClipboardFormat();
        if (cfPng != 0 &&
            (TryQueryHGlobal(pDataObj, cfPng, out bool pngNotImpl) || pngNotImpl) &&
            TryGetHGlobal(pDataObj, cfPng, out Win32Native.STGMEDIUM pngMedium))
        {
            try
            {
                byte[]? pngRaw = ReadBytesFromHGlobal(pngMedium.unionmember, MaxImagePayloadBytes);
                if (pngRaw != null && pngRaw.Length >= 8 && HasPngSignature(pngRaw))
                {
                    imageBytes = pngRaw;
                    imageFormat = MacDataFormats.ImagePng;
                    return;
                }
            }
            finally
            {
                Win32Native.ReleaseStgMedium(ref pngMedium);
            }
        }

        // 2. Standard CF_DIB (8) wrapped with a 14-byte BITMAPFILEHEADER into valid BMP bytes
        if ((TryQueryHGlobal(pDataObj, CfDib, out bool dibNotImpl) || dibNotImpl) &&
            TryGetHGlobal(pDataObj, CfDib, out Win32Native.STGMEDIUM dibMedium))
        {
            try
            {
                byte[]? dibRaw = ReadBytesFromHGlobal(dibMedium.unionmember, MaxImagePayloadBytes);
                byte[]? bmp = WrapDibAsBmp(dibRaw);
                if (bmp != null)
                {
                    imageBytes = bmp;
                    imageFormat = "image/bmp";
                    return;
                }
            }
            finally
            {
                Win32Native.ReleaseStgMedium(ref dibMedium);
            }
        }

        // 3. Fallback CF_DIBV5 (17) wrapped as BMP bytes
        if ((TryQueryHGlobal(pDataObj, CfDibV5, out bool dibV5NotImpl) || dibV5NotImpl) &&
            TryGetHGlobal(pDataObj, CfDibV5, out Win32Native.STGMEDIUM dibV5Medium))
        {
            try
            {
                byte[]? dibV5Raw = ReadBytesFromHGlobal(dibV5Medium.unionmember, MaxImagePayloadBytes);
                byte[]? bmp = WrapDibAsBmp(dibV5Raw);
                if (bmp != null)
                {
                    imageBytes = bmp;
                    imageFormat = "image/bmp";
                }
            }
            finally
            {
                Win32Native.ReleaseStgMedium(ref dibV5Medium);
            }
        }
    }

    private static List<string>? CollectExplicitCustomFormatNames(IReadOnlyCollection<string>? requestedFormats)
    {
        List<string>? result = null;
        HashSet<string>? seen = null;

        lock (CustomFormatLock)
        {
            if (s_registeredCustomFormatNames.Count > 0)
            {
                result = new List<string>(s_registeredCustomFormatNames.Count);
                seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string name in s_registeredCustomFormatNames)
                {
                    if (seen.Add(name))
                        result.Add(name);
                }
            }
        }

        if (requestedFormats != null && requestedFormats.Count > 0)
        {
            foreach (string rawName in requestedFormats)
            {
                if (rawName == null || string.IsNullOrWhiteSpace(rawName))
                    continue;

                string trimmed = rawName.Trim();
                if (IsBuiltInRichClipboardFormatName(trimmed))
                    continue;

                result ??= new List<string>(requestedFormats.Count);
                seen ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (seen.Add(trimmed))
                    result.Add(trimmed);
            }
        }

        return result;
    }

    private static Dictionary<string, byte[]>? ExtractCustomFormats(
        IntPtr pDataObj,
        IReadOnlyCollection<string>? requestedFormats)
    {
        Dictionary<string, byte[]>? extracted = null;
        HashSet<ushort>? attemptedIds = null;

        // Pass 1: Explicitly requested and globally registered custom formats.
        List<string>? explicitNames = CollectExplicitCustomFormatNames(requestedFormats);
        if (explicitNames != null)
        {
            for (int i = 0; i < explicitNames.Count; i++)
            {
                string formatName = explicitNames[i];
                ushort cfFormat = GetOrRegisterClipboardFormat(formatName);
                if (cfFormat == 0)
                    continue;

                attemptedIds ??= new HashSet<ushort>();
                if (!attemptedIds.Add(cfFormat))
                    continue;

                if ((TryQueryHGlobal(pDataObj, cfFormat, out bool notImpl) || notImpl) &&
                    TryGetHGlobal(pDataObj, cfFormat, out Win32Native.STGMEDIUM medium))
                {
                    try
                    {
                        byte[]? payload = ReadBytesFromHGlobal(medium.unionmember, MaxExplicitCustomPayloadBytes);
                        if (payload != null)
                        {
                            extracted ??= new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                            extracted[formatName] = payload;
                        }
                    }
                    finally
                    {
                        Win32Native.ReleaseStgMedium(ref medium);
                    }
                }
            }
        }

        // Pass 2: Safe bounded IDataObject::EnumFormatEtc(DATADIR_GET) discovery for custom registered formats (>= 0xC000).
        if (InvokeDataObjectEnumFormatEtc(pDataObj, Win32Native.DATADIR_GET, out IntPtr pEnum) == Win32Native.S_OK &&
            pEnum != IntPtr.Zero)
        {
            try
            {
                int scanned = 0;
                int autoDiscovered = 0;
                char[]? nameBuffer = null;

                while (scanned < MaxEnumeratedFormatsScan && autoDiscovered < MaxAutoDiscoveredCustomFormats)
                {
                    int nextHr = InvokeEnumFormatEtcNext(pEnum, out Win32Native.FORMATETC fmt, out uint fetched);
                    if (nextHr != Win32Native.S_OK || fetched == 0)
                        break;

                    scanned++;
                    if (fmt.ptd != IntPtr.Zero)
                        Marshal.FreeCoTaskMem(fmt.ptd);

                    if (fmt.cfFormat < MinRegisteredClipboardFormat ||
                        fmt.dwAspect != Win32Native.DVASPECT_CONTENT ||
                        (fmt.lindex != -1 && fmt.lindex != 0) ||
                        (fmt.tymed & Win32Native.TYMED_HGLOBAL) == 0)
                    {
                        continue;
                    }

                    attemptedIds ??= new HashSet<ushort>();
                    if (!attemptedIds.Add(fmt.cfFormat))
                        continue;

                    nameBuffer ??= new char[256];
                    int nameLen = GetClipboardFormatNameW(fmt.cfFormat, nameBuffer, nameBuffer.Length);
                    if (nameLen <= 0 || nameLen >= nameBuffer.Length)
                        continue;

                    string formatName = new string(nameBuffer, 0, nameLen);
                    if (IgnoredEnumeratedShellFormats.Contains(formatName))
                        continue;

                    if (extracted != null && extracted.ContainsKey(formatName))
                        continue;

                    if (TryGetHGlobal(pDataObj, fmt.cfFormat, out Win32Native.STGMEDIUM medium, fmt.lindex))
                    {
                        try
                        {
                            byte[]? payload = ReadBytesFromHGlobal(medium.unionmember, MaxEnumeratedCustomPayloadBytes);
                            if (payload != null)
                            {
                                extracted ??= new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                                extracted[formatName] = payload;
                                autoDiscovered++;
                            }
                        }
                        finally
                        {
                            Win32Native.ReleaseStgMedium(ref medium);
                        }
                    }
                }
            }
            catch
            {
                // Ignore malformed IEnumFORMATETC implementations from external COM sources.
            }
            finally
            {
                InvokeUnknownRelease(pEnum);
            }
        }

        return extracted;
    }

    /// <summary>
    /// Parses a Windows <c>CF_HTML</c> (<c>"HTML Format"</c>) UTF-8 byte payload and extracts the exact HTML fragment
    /// bounded by <c>StartFragment</c>..<c>EndFragment</c> UTF-8 byte offsets (safely preserving multi-byte CJK and
    /// Emoji UTF-8 sequences), falling back to <c>&lt;!--StartFragment--&gt;</c>..<c>&lt;!--EndFragment--&gt;</c>
    /// comment markers or <c>StartHTML</c>..<c>EndHTML</c> when header offsets are absent or invalid.
    /// </summary>
    public static string? ParseCfHtmlFragment(byte[]? cfHtmlUtf8Bytes)
    {
        if (cfHtmlUtf8Bytes == null || cfHtmlUtf8Bytes.Length == 0)
            return null;

        return ParseCfHtmlFragmentCore(cfHtmlUtf8Bytes, cfHtmlUtf8Bytes.Length);
    }

    internal static string ExtractCfHtmlFragment(byte[] utf8Bytes, int length) =>
        ParseCfHtmlFragmentCore(utf8Bytes, length) ?? string.Empty;

    private static string? ParseCfHtmlFragmentCore(byte[]? utf8Bytes, int length)
    {
        if (utf8Bytes == null || utf8Bytes.Length == 0 || length <= 0)
            return null;

        int safeLength = Math.Min(utf8Bytes.Length, length);
        int nullIndex = Array.IndexOf(utf8Bytes, (byte)0, 0, safeLength);
        int effectiveLength = nullIndex >= 0 ? nullIndex : safeLength;
        if (effectiveLength <= 0)
            return null;

        int headerScanLimit = Math.Min(effectiveLength, MaxCfHtmlHeaderScanBytes);
        string headerRegion = Encoding.UTF8.GetString(utf8Bytes, 0, headerScanLimit);
        ParseCfHtmlHeaderOffsets(
            headerRegion,
            out int startHtml,
            out int endHtml,
            out int startFrag,
            out int endFrag);

        if (startFrag >= 0 &&
            endFrag >= startFrag &&
            endFrag <= effectiveLength)
        {
            return endFrag == startFrag
                ? string.Empty
                : Encoding.UTF8.GetString(utf8Bytes, startFrag, endFrag - startFrag);
        }

        string full = Encoding.UTF8.GetString(utf8Bytes, 0, effectiveLength);
        const string startMarker = "<!--StartFragment-->";
        const string endMarker = "<!--EndFragment-->";
        int startIdx = full.IndexOf(startMarker, StringComparison.OrdinalIgnoreCase);
        if (startIdx >= 0)
        {
            int contentStart = startIdx + startMarker.Length;
            int endIdx = full.IndexOf(endMarker, contentStart, StringComparison.OrdinalIgnoreCase);
            if (endIdx >= contentStart)
                return full.Substring(contentStart, endIdx - contentStart);
        }

        if (startHtml >= 0 &&
            endHtml >= startHtml &&
            endHtml <= effectiveLength)
        {
            return endHtml == startHtml
                ? string.Empty
                : Encoding.UTF8.GetString(utf8Bytes, startHtml, endHtml - startHtml);
        }

        return full.Length > 0 && full[0] == '\uFEFF' ? full.Substring(1) : full;
    }

    private static void ParseCfHtmlHeaderOffsets(
        string headerRegion,
        out int startHtml,
        out int endHtml,
        out int startFragment,
        out int endFragment)
    {
        startHtml = -1;
        endHtml = -1;
        startFragment = -1;
        endFragment = -1;

        if (string.IsNullOrEmpty(headerRegion))
            return;

        int lineStart = 0;
        int headerLen = headerRegion.Length;
        while (lineStart < headerLen)
        {
            int lineEnd = headerRegion.IndexOf('\n', lineStart);
            if (lineEnd < 0)
                lineEnd = headerLen;

            int segStart = lineStart;
            int segEnd = lineEnd;
            lineStart = lineEnd + 1;

            while (segStart < segEnd &&
                   (headerRegion[segStart] == ' ' ||
                    headerRegion[segStart] == '\t' ||
                    headerRegion[segStart] == '\r' ||
                    headerRegion[segStart] == '\uFEFF'))
            {
                segStart++;
            }

            while (segEnd > segStart &&
                   (headerRegion[segEnd - 1] == ' ' ||
                    headerRegion[segEnd - 1] == '\t' ||
                    headerRegion[segEnd - 1] == '\r'))
            {
                segEnd--;
            }

            int segLen = segEnd - segStart;
            if (segLen <= 0)
                continue;

            // Stop immediately upon encountering HTML markup so body text cannot spoof header offsets.
            if (headerRegion[segStart] == '<')
                break;

            if (startFragment < 0 && TryMatchHeaderKeyOffset(headerRegion, segStart, segEnd, "StartFragment:", out int sf))
                startFragment = sf;
            else if (endFragment < 0 && TryMatchHeaderKeyOffset(headerRegion, segStart, segEnd, "EndFragment:", out int ef))
                endFragment = ef;
            else if (startHtml < 0 && TryMatchHeaderKeyOffset(headerRegion, segStart, segEnd, "StartHTML:", out int sh))
                startHtml = sh;
            else if (endHtml < 0 && TryMatchHeaderKeyOffset(headerRegion, segStart, segEnd, "EndHTML:", out int eh))
                endHtml = eh;
        }
    }

    private static bool TryMatchHeaderKeyOffset(
        string headerRegion,
        int segStart,
        int segEnd,
        string key,
        out int offset)
    {
        offset = -1;
        int segLen = segEnd - segStart;
        if (segLen < key.Length ||
            string.Compare(headerRegion, segStart, key, 0, key.Length, StringComparison.OrdinalIgnoreCase) != 0)
        {
            return false;
        }

        int pos = segStart + key.Length;
        while (pos < segEnd && (headerRegion[pos] == ' ' || headerRegion[pos] == '\t'))
            pos++;

        int numStart = pos;
        while (pos < segEnd && headerRegion[pos] >= '0' && headerRegion[pos] <= '9')
            pos++;

        if (pos > numStart &&
            int.TryParse(
                headerRegion.Substring(numStart, pos - numStart),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out int parsed) &&
            parsed >= 0)
        {
            offset = parsed;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Builds a spec-compliant Windows <c>CF_HTML</c> (<c>Version:0.9</c>) null-terminated UTF-8 byte array
    /// with 10-digit zero-padded UTF-8 byte offsets (<c>StartHTML</c>, <c>EndHTML</c>, <c>StartFragment</c>,
    /// <c>EndFragment</c>) and an optional sanitized <c>SourceURL</c> header.
    /// </summary>
    public static byte[] BuildCfHtmlPayload(string htmlFragment, string? sourceUrl = null)
    {
        string safeFragment = htmlFragment ?? string.Empty;
        string? sanitizedUrl = SanitizeCfHtmlSourceUrl(sourceUrl);

        const string headerTemplate =
            "Version:0.9\r\n" +
            "StartHTML:{0:D10}\r\n" +
            "EndHTML:{1:D10}\r\n" +
            "StartFragment:{2:D10}\r\n" +
            "EndFragment:{3:D10}\r\n";
        const string prefix = "<html><body>\r\n<!--StartFragment-->";
        const string suffix = "<!--EndFragment-->\r\n</body></html>";

        byte[] sourceUrlBytes = sanitizedUrl != null
            ? Encoding.UTF8.GetBytes("SourceURL:" + sanitizedUrl + "\r\n")
            : Array.Empty<byte>();
        byte[] prefixBytes = Encoding.UTF8.GetBytes(prefix);
        byte[] fragmentBytes = Encoding.UTF8.GetBytes(safeFragment);
        byte[] suffixBytes = Encoding.UTF8.GetBytes(suffix);

        int fixedHeaderByteLen = Encoding.UTF8.GetByteCount(
            string.Format(CultureInfo.InvariantCulture, headerTemplate, 0, 0, 0, 0));

        int startHtml = checked(fixedHeaderByteLen + sourceUrlBytes.Length);
        int startFragment = checked(startHtml + prefixBytes.Length);
        int endFragment = checked(startFragment + fragmentBytes.Length);
        int endHtml = checked(endFragment + suffixBytes.Length);

        string header = string.Format(
            CultureInfo.InvariantCulture,
            headerTemplate,
            startHtml,
            endHtml,
            startFragment,
            endFragment);
        byte[] headerBytes = Encoding.UTF8.GetBytes(header);

        byte[] terminated = new byte[checked(endHtml + 1)];
        int offset = 0;
        Buffer.BlockCopy(headerBytes, 0, terminated, offset, headerBytes.Length);
        offset += headerBytes.Length;

        if (sourceUrlBytes.Length > 0)
        {
            Buffer.BlockCopy(sourceUrlBytes, 0, terminated, offset, sourceUrlBytes.Length);
            offset += sourceUrlBytes.Length;
        }

        Buffer.BlockCopy(prefixBytes, 0, terminated, offset, prefixBytes.Length);
        offset += prefixBytes.Length;

        if (fragmentBytes.Length > 0)
        {
            Buffer.BlockCopy(fragmentBytes, 0, terminated, offset, fragmentBytes.Length);
            offset += fragmentBytes.Length;
        }

        Buffer.BlockCopy(suffixBytes, 0, terminated, offset, suffixBytes.Length);
        terminated[terminated.Length - 1] = 0;
        return terminated;
    }

    private static string? SanitizeCfHtmlSourceUrl(string? sourceUrl)
    {
        if (sourceUrl == null || string.IsNullOrWhiteSpace(sourceUrl))
            return null;

        string trimmed = sourceUrl.Trim();
        if (trimmed.IndexOf('\r') < 0 && trimmed.IndexOf('\n') < 0 && trimmed.IndexOf('\0') < 0)
            return trimmed;

        var sb = new StringBuilder(trimmed.Length);
        for (int i = 0; i < trimmed.Length; i++)
        {
            char ch = trimmed[i];
            if (ch != '\r' && ch != '\n' && ch != '\0')
                sb.Append(ch);
        }

        return sb.Length > 0 ? sb.ToString() : null;
    }

    /// <summary>
    /// Wraps raw Windows <c>CF_DIB</c> or <c>CF_DIBV5</c> bytes with a valid 14-byte <c>BITMAPFILEHEADER</c>,
    /// returning a standard <c>.bmp</c> file byte array, or <c>null</c> when the DIB header is invalid.
    /// </summary>
    public static byte[]? WrapDibAsBmp(byte[]? dibBytes)
    {
        if (dibBytes == null || dibBytes.Length < 16)
            return null;

        uint headerSize = ReadUInt32LE(dibBytes, 0);
        if (headerSize < 12u || headerSize > (uint)dibBytes.Length)
            return null;

        ulong colorTableBytes = 0UL;
        if (headerSize == 12u)
        {
            ushort bitCount = ReadUInt16LE(dibBytes, 10);
            if (bitCount > 0 && bitCount <= 8)
                colorTableBytes = (1UL << bitCount) * 3UL;
        }
        else if (headerSize >= 40u)
        {
            ushort bitCount = ReadUInt16LE(dibBytes, 14);
            uint compression = ReadUInt32LE(dibBytes, 16);
            uint clrUsed = ReadUInt32LE(dibBytes, 32);

            if (bitCount > 0 && bitCount <= 8)
            {
                ulong colorCount = clrUsed != 0u ? clrUsed : (1UL << bitCount);
                colorTableBytes = colorCount * 4UL;
            }
            else if (headerSize == 40u && compression == BiBitfields)
            {
                colorTableBytes = 12UL + ((ulong)clrUsed * 4UL);
            }
            else if (headerSize == 40u && compression == BiAlphaBitfields)
            {
                colorTableBytes = 16UL + ((ulong)clrUsed * 4UL);
            }
            else if (clrUsed > 0u)
            {
                colorTableBytes = (ulong)clrUsed * 4UL;
            }
        }
        else
        {
            return null;
        }

        ulong fileSize = 14UL + (ulong)dibBytes.Length;
        if (fileSize > (ulong)int.MaxValue)
            return null;

        ulong pixelOffset = 14UL + headerSize + colorTableBytes;
        if (pixelOffset < 14UL + headerSize || pixelOffset > fileSize)
            pixelOffset = 14UL + headerSize;

        byte[] bmpBytes = new byte[(int)fileSize];
        bmpBytes[0] = (byte)'B';
        bmpBytes[1] = (byte)'M';
        WriteUInt32LE(bmpBytes, 2, unchecked((uint)fileSize));
        WriteUInt32LE(bmpBytes, 10, unchecked((uint)pixelOffset));
        Buffer.BlockCopy(dibBytes, 0, bmpBytes, 14, dibBytes.Length);
        return bmpBytes;
    }

    internal static bool HasPngSignature(byte[] bytes) =>
        bytes.Length >= 8 &&
        bytes[0] == 0x89 &&
        bytes[1] == 0x50 &&
        bytes[2] == 0x4E &&
        bytes[3] == 0x47 &&
        bytes[4] == 0x0D &&
        bytes[5] == 0x0A &&
        bytes[6] == 0x1A &&
        bytes[7] == 0x0A;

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

    internal static void EncodeImageToPngAndDib(
        MacImageSource image,
        out byte[]? pngBytes,
        out byte[]? dibBytes)
    {
        pngBytes = null;
        dibBytes = null;

        if (image.IsEncoded && image.EncodedBytes != null && HasPngSignature(image.EncodedBytes))
        {
            byte[] copy = new byte[image.EncodedBytes.Length];
            Buffer.BlockCopy(image.EncodedBytes, 0, copy, 0, image.EncodedBytes.Length);
            pngBytes = copy;
        }

        try
        {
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
        catch
        {
            // Keep any already-extracted PNG bytes if Skia decode/encode fails.
        }
    }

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

        int headerSize = sizeof(Win32Native.BITMAPINFOHEADER);
        byte[] dib = new byte[checked(headerSize + pixelBytes)];
        var header = new Win32Native.BITMAPINFOHEADER
        {
            biSize = (uint)headerSize,
            biWidth = width,
            biHeight = height,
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

    internal static IntPtr AllocateNullTerminatedUtf8HGlobal(string text)
    {
        string safe = text ?? string.Empty;
        int byteCount = Encoding.UTF8.GetByteCount(safe);
        byte[] buffer = new byte[byteCount + 1];
        if (byteCount > 0)
            Encoding.UTF8.GetBytes(safe, 0, safe.Length, buffer, 0);
        buffer[byteCount] = 0;
        return AllocateBytesHGlobal(buffer);
    }

    internal static IntPtr AllocateUnicodeTextHGlobal(string text)
    {
        int charCount = text.Length + 1;
        ulong byteCount = (ulong)charCount * sizeof(char);
        IntPtr hGlobal = Win32Native.GlobalAlloc(Win32Native.GMEM_MOVEABLE | Win32Native.GMEM_ZEROINIT, new UIntPtr(byteCount));
        if (hGlobal == IntPtr.Zero)
            return IntPtr.Zero;

        IntPtr locked = Win32Native.GlobalLock(hGlobal);
        if (locked == IntPtr.Zero)
        {
            Win32Native.GlobalFree(hGlobal);
            return IntPtr.Zero;
        }

        try
        {
            char[] buffer = new char[charCount];
            if (text.Length > 0)
                text.CopyTo(0, buffer, 0, text.Length);
            buffer[text.Length] = '\0';
            Marshal.Copy(buffer, 0, locked, charCount);
        }
        finally
        {
            Win32Native.GlobalUnlock(hGlobal);
        }

        return hGlobal;
    }

    internal static unsafe IntPtr AllocateHDropHGlobal(IReadOnlyList<string> files)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < files.Count; i++)
        {
            string path = files[i];
            if (!string.IsNullOrWhiteSpace(path))
            {
                sb.Append(path);
                sb.Append('\0');
            }
        }

        if (sb.Length == 0)
            return IntPtr.Zero;

        sb.Append('\0'); // Double-null terminator
        byte[] pathBytes = Encoding.Unicode.GetBytes(sb.ToString());
        int headerSize = sizeof(Win32Native.DROPFILES);
        ulong totalBytes = (ulong)(headerSize + pathBytes.Length);

        IntPtr hGlobal = Win32Native.GlobalAlloc(Win32Native.GMEM_MOVEABLE | Win32Native.GMEM_ZEROINIT, new UIntPtr(totalBytes));
        if (hGlobal == IntPtr.Zero)
            return IntPtr.Zero;

        IntPtr locked = Win32Native.GlobalLock(hGlobal);
        if (locked == IntPtr.Zero)
        {
            Win32Native.GlobalFree(hGlobal);
            return IntPtr.Zero;
        }

        try
        {
            var header = new Win32Native.DROPFILES
            {
                pFiles = (uint)headerSize,
                pt = default,
                fNC = 0,
                fWide = 1
            };
            *(Win32Native.DROPFILES*)locked.ToPointer() = header;
            Marshal.Copy(pathBytes, 0, IntPtr.Add(locked, headerSize), pathBytes.Length);
        }
        finally
        {
            Win32Native.GlobalUnlock(hGlobal);
        }

        return hGlobal;
    }

    internal static IntPtr AllocateBytesHGlobal(byte[] bytes)
    {
        if (bytes == null || bytes.Length == 0)
            return IntPtr.Zero;

        IntPtr hGlobal = Win32Native.GlobalAlloc(
            Win32Native.GMEM_MOVEABLE | Win32Native.GMEM_ZEROINIT,
            new UIntPtr((ulong)bytes.Length));
        if (hGlobal == IntPtr.Zero)
            return IntPtr.Zero;

        IntPtr locked = Win32Native.GlobalLock(hGlobal);
        if (locked == IntPtr.Zero)
        {
            Win32Native.GlobalFree(hGlobal);
            return IntPtr.Zero;
        }

        try
        {
            Marshal.Copy(bytes, 0, locked, bytes.Length);
        }
        finally
        {
            Win32Native.GlobalUnlock(hGlobal);
        }

        return hGlobal;
    }

#if NET8_0_OR_GREATER
    private static unsafe int InvokeDataObjectQueryGetData(IntPtr pDataObj, Win32Native.FORMATETC format)
    {
        IntPtr* vtable = *(IntPtr**)pDataObj;
        if (vtable == null || vtable[5] == IntPtr.Zero)
            return Win32Native.E_POINTER;

        return ((delegate* unmanaged[Stdcall]<IntPtr, Win32Native.FORMATETC*, int>)vtable[5])(pDataObj, &format);
    }

    private static unsafe int InvokeDataObjectGetData(
        IntPtr pDataObj,
        Win32Native.FORMATETC format,
        out Win32Native.STGMEDIUM medium)
    {
        Win32Native.STGMEDIUM localMedium = default;
        IntPtr* vtable = *(IntPtr**)pDataObj;
        if (vtable == null || vtable[3] == IntPtr.Zero)
        {
            medium = default;
            return Win32Native.E_POINTER;
        }

        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, Win32Native.FORMATETC*, Win32Native.STGMEDIUM*, int>)vtable[3])(
            pDataObj,
            &format,
            &localMedium);
        medium = localMedium;
        return hr;
    }

    private static unsafe int InvokeDataObjectEnumFormatEtc(IntPtr pDataObj, uint dwDirection, out IntPtr pEnum)
    {
        IntPtr localEnum = IntPtr.Zero;
        IntPtr* vtable = *(IntPtr**)pDataObj;
        if (vtable == null || vtable[8] == IntPtr.Zero)
        {
            pEnum = IntPtr.Zero;
            return Win32Native.E_POINTER;
        }

        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)vtable[8])(pDataObj, dwDirection, &localEnum);
        pEnum = localEnum;
        return hr;
    }

    private static unsafe int InvokeEnumFormatEtcNext(
        IntPtr pEnum,
        out Win32Native.FORMATETC format,
        out uint fetched)
    {
        Win32Native.FORMATETC localFormat = default;
        uint localFetched = 0;
        IntPtr* vtable = *(IntPtr**)pEnum;
        if (vtable == null || vtable[3] == IntPtr.Zero)
        {
            format = default;
            fetched = 0;
            return Win32Native.E_POINTER;
        }

        int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, Win32Native.FORMATETC*, uint*, int>)vtable[3])(
            pEnum,
            1u,
            &localFormat,
            &localFetched);
        format = localFormat;
        fetched = localFetched;
        return hr;
    }

    private static unsafe uint InvokeUnknownRelease(IntPtr pUnk)
    {
        if (pUnk == IntPtr.Zero)
            return 0u;

        IntPtr* vtable = *(IntPtr**)pUnk;
        if (vtable == null || vtable[2] == IntPtr.Zero)
            return 0u;

        return ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vtable[2])(pUnk);
    }
#else
    private static int InvokeDataObjectQueryGetData(IntPtr pDataObj, Win32Native.FORMATETC format) =>
        GetComVtableDelegate<DataObjectQueryGetDataDelegate>(pDataObj, 5)(pDataObj, ref format);

    private static int InvokeDataObjectGetData(
        IntPtr pDataObj,
        Win32Native.FORMATETC format,
        out Win32Native.STGMEDIUM medium) =>
        GetComVtableDelegate<DataObjectGetDataDelegate>(pDataObj, 3)(pDataObj, ref format, out medium);

    private static int InvokeDataObjectEnumFormatEtc(IntPtr pDataObj, uint dwDirection, out IntPtr pEnum) =>
        GetComVtableDelegate<DataObjectEnumFormatEtcDelegate>(pDataObj, 8)(pDataObj, dwDirection, out pEnum);

    private static int InvokeEnumFormatEtcNext(
        IntPtr pEnum,
        out Win32Native.FORMATETC format,
        out uint fetched) =>
        GetComVtableDelegate<EnumFormatEtcNextDelegate>(pEnum, 3)(pEnum, 1u, out format, out fetched);

    private static uint InvokeUnknownRelease(IntPtr pUnk) =>
        pUnk != IntPtr.Zero ? GetComVtableDelegate<UnknownReleaseDelegate>(pUnk, 2)(pUnk) : 0u;

    private static T GetComVtableDelegate<T>(IntPtr comPtr, int slotIndex) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comPtr);
        IntPtr fnPtr = Marshal.ReadIntPtr(vtable, slotIndex * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fnPtr);
    }
#endif
}

/// <summary>
/// Base helper managing a NativeAOT-safe manual COM object allocation, vtable slot wiring,
/// reference counting, and GC pinning until the final COM <c>Release</c> drops refcount to zero.
/// Uses static <c>[UnmanagedCallersOnly]</c> vtables on .NET 8+ and delegate-backed vtables on .NET Framework 4.8.
/// </summary>
internal abstract class Win32ManualComObject
{
#if NET8_0_OR_GREATER
    [StructLayout(LayoutKind.Sequential)]
    private struct NativeComInstance
    {
        public IntPtr Vtable;
        public IntPtr SelfHandle;
    }
#else
    protected readonly struct ComVtableSlot
    {
        public ComVtableSlot(Delegate managedDelegate, IntPtr functionPointer)
        {
            ManagedDelegate = managedDelegate;
            FunctionPointer = functionPointer;
        }

        public Delegate ManagedDelegate { get; }
        public IntPtr FunctionPointer { get; }
    }

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryInterfaceDelegate(IntPtr self, IntPtr riidPtr, IntPtr ppvObject);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint AddRefDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ReleaseDelegate(IntPtr self);

    private Delegate[]? _pinnedDelegates;
    private IntPtr _vtablePtr;
#endif

    private readonly Guid _interfaceIid;
    private IntPtr _comPtr;
    private GCHandle _selfPin;
    private int _refCount = 1;
    private int _freed;
    private int _ownerRefReleased;

    protected Win32ManualComObject(Guid interfaceIid)
    {
        _interfaceIid = interfaceIid;
    }

    public IntPtr ComPointer => _comPtr;

#if NET8_0_OR_GREATER
    protected static unsafe IntPtr* AllocateStaticVtable(Type ownerType, int interfaceSlotCount)
    {
        int totalSlots = checked(3 + interfaceSlotCount);
        IntPtr* vtable = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(
            ownerType,
            checked(totalSlots * IntPtr.Size));
        vtable[0] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, int>)&QueryInterfaceNative;
        vtable[1] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&AddRefNative;
        vtable[2] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint>)&ReleaseNative;
        return vtable;
    }

    protected unsafe void InitializeStaticVtable(IntPtr vtablePtr)
    {
        GCHandle pin = GCHandle.Alloc(this);
        try
        {
            IntPtr mem = Marshal.AllocHGlobal(sizeof(NativeComInstance));
            NativeComInstance* instance = (NativeComInstance*)mem;
            instance->Vtable = vtablePtr;
            instance->SelfHandle = GCHandle.ToIntPtr(pin);
            _selfPin = pin;
            _comPtr = mem;
        }
        catch
        {
            if (pin.IsAllocated)
                pin.Free();
            throw;
        }
    }

    protected static unsafe T? TryGetManagedInstance<T>(IntPtr self) where T : Win32ManualComObject
    {
        if (self == IntPtr.Zero)
            return null;

        IntPtr handlePtr = ((NativeComInstance*)self)->SelfHandle;
        if (handlePtr == IntPtr.Zero)
            return null;

        GCHandle handle = GCHandle.FromIntPtr(handlePtr);
        return handle.IsAllocated ? handle.Target as T : null;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int QueryInterfaceNative(IntPtr self, IntPtr riidPtr, IntPtr ppvObject)
    {
        if (ppvObject == IntPtr.Zero)
            return Win32Native.E_POINTER;

        try
        {
            Win32ManualComObject? instance = TryGetManagedInstance<Win32ManualComObject>(self);
            if (instance == null)
            {
                Marshal.WriteIntPtr(ppvObject, IntPtr.Zero);
                return Win32Native.E_NOINTERFACE;
            }

            return instance.QueryInterfaceImpl(self, riidPtr, ppvObject);
        }
        catch
        {
            Marshal.WriteIntPtr(ppvObject, IntPtr.Zero);
            return Win32Native.E_UNEXPECTED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static uint AddRefNative(IntPtr self)
    {
        try
        {
            Win32ManualComObject? instance = TryGetManagedInstance<Win32ManualComObject>(self);
            return instance != null ? instance.AddRefImpl(self) : 0u;
        }
        catch
        {
            return 0u;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static uint ReleaseNative(IntPtr self)
    {
        try
        {
            Win32ManualComObject? instance = TryGetManagedInstance<Win32ManualComObject>(self);
            return instance != null ? instance.ReleaseImpl(self) : 0u;
        }
        catch
        {
            return 0u;
        }
    }
#else
    protected static ComVtableSlot BindSlot<TDelegate>(TDelegate del) where TDelegate : Delegate =>
        new(del, Marshal.GetFunctionPointerForDelegate<TDelegate>(del));

    protected void InitializeVtable(params ComVtableSlot[] interfaceSlots)
    {
        int totalSlots = 3 + interfaceSlots.Length;
        _pinnedDelegates = new Delegate[totalSlots];

        ComVtableSlot qiSlot = BindSlot<QueryInterfaceDelegate>(QueryInterfaceImpl);
        ComVtableSlot addRefSlot = BindSlot<AddRefDelegate>(AddRefImpl);
        ComVtableSlot releaseSlot = BindSlot<ReleaseDelegate>(ReleaseImpl);

        _pinnedDelegates[0] = qiSlot.ManagedDelegate;
        _pinnedDelegates[1] = addRefSlot.ManagedDelegate;
        _pinnedDelegates[2] = releaseSlot.ManagedDelegate;

        _selfPin = GCHandle.Alloc(this);
        _vtablePtr = Marshal.AllocHGlobal(checked(totalSlots * IntPtr.Size));
        Marshal.WriteIntPtr(_vtablePtr, 0, qiSlot.FunctionPointer);
        Marshal.WriteIntPtr(_vtablePtr, IntPtr.Size, addRefSlot.FunctionPointer);
        Marshal.WriteIntPtr(_vtablePtr, 2 * IntPtr.Size, releaseSlot.FunctionPointer);

        for (int i = 0; i < interfaceSlots.Length; i++)
        {
            _pinnedDelegates[3 + i] = interfaceSlots[i].ManagedDelegate;
            Marshal.WriteIntPtr(_vtablePtr, (3 + i) * IntPtr.Size, interfaceSlots[i].FunctionPointer);
        }

        _comPtr = Marshal.AllocHGlobal(IntPtr.Size);
        Marshal.WriteIntPtr(_comPtr, _vtablePtr);
    }
#endif

    public void ReleaseOwnerRef()
    {
        if (Interlocked.Exchange(ref _ownerRefReleased, 1) == 0)
        {
            ReleaseImpl(_comPtr);
        }
    }

    private unsafe int QueryInterfaceImpl(IntPtr self, IntPtr riidPtr, IntPtr ppvObject)
    {
        if (ppvObject == IntPtr.Zero)
            return Win32Native.E_POINTER;

        Marshal.WriteIntPtr(ppvObject, IntPtr.Zero);
        if (riidPtr == IntPtr.Zero)
            return Win32Native.E_NOINTERFACE;

        Guid riid = *(Guid*)riidPtr.ToPointer();
        if (riid == Win32OleDragDrop.IidUnknown || riid == _interfaceIid)
        {
            AddRefImpl(self);
            Marshal.WriteIntPtr(ppvObject, self);
            return Win32Native.S_OK;
        }

        return Win32Native.E_NOINTERFACE;
    }

    private uint AddRefImpl(IntPtr self) =>
        unchecked((uint)Interlocked.Increment(ref _refCount));

    private uint ReleaseImpl(IntPtr self)
    {
        int remaining = Interlocked.Decrement(ref _refCount);
        if (remaining <= 0)
        {
            FreeNativeResources();
            return 0;
        }

        return unchecked((uint)remaining);
    }

    private unsafe void FreeNativeResources()
    {
        if (Interlocked.Exchange(ref _freed, 1) != 0)
            return;

        IntPtr comPtr = Interlocked.Exchange(ref _comPtr, IntPtr.Zero);
#if NET8_0_OR_GREATER
        if (comPtr != IntPtr.Zero)
        {
            NativeComInstance* instance = (NativeComInstance*)comPtr;
            instance->SelfHandle = IntPtr.Zero;
            instance->Vtable = IntPtr.Zero;
            Marshal.FreeHGlobal(comPtr);
        }
#else
        IntPtr vtablePtr = Interlocked.Exchange(ref _vtablePtr, IntPtr.Zero);
        Delegate[]? delegates = Interlocked.Exchange(ref _pinnedDelegates, null);
        if (delegates != null)
            Array.Clear(delegates, 0, delegates.Length);

        if (comPtr != IntPtr.Zero)
            Marshal.FreeHGlobal(comPtr);
        if (vtablePtr != IntPtr.Zero)
            Marshal.FreeHGlobal(vtablePtr);
#endif
        if (_selfPin.IsAllocated)
            _selfPin.Free();
    }
}

/// <summary>
/// Manual COM vtable <c>IDropTarget</c> registered on a Win32 HWND via <c>ole32.dll!RegisterDragDrop</c>
/// for live OS drag-over feedback and rich multi-format drop extraction (<c>CF_HDROP</c>, <c>CF_UNICODETEXT</c>,
/// <c>"HTML Format"</c>, <c>"Rich Text Format"</c>, <c>"PNG"</c>/<c>CF_DIB</c>, and custom registered formats).
/// </summary>
internal sealed class Win32OleDropTarget : Win32ManualComObject, IDisposable
{
#if NET8_0_OR_GREATER
    private static readonly IntPtr s_vtablePtr = CreateVtable();

    private static unsafe IntPtr CreateVtable()
    {
        IntPtr* vtable = AllocateStaticVtable(typeof(Win32OleDropTarget), 4);
        vtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, Win32Native.POINTL, IntPtr, int>)&DragEnterNative;
        vtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, Win32Native.POINTL, IntPtr, int>)&DragOverNative;
        vtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int>)&DragLeaveNative;
        vtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, Win32Native.POINTL, IntPtr, int>)&DropNative;
        return (IntPtr)vtable;
    }
#else
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DragEnterDelegate(
        IntPtr self,
        IntPtr pDataObj,
        uint grfKeyState,
        Win32Native.POINTL pt,
        IntPtr pdwEffect);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DragOverDelegate(
        IntPtr self,
        uint grfKeyState,
        Win32Native.POINTL pt,
        IntPtr pdwEffect);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DragLeaveDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DropDelegate(
        IntPtr self,
        IntPtr pDataObj,
        uint grfKeyState,
        Win32Native.POINTL pt,
        IntPtr pdwEffect);
#endif

    private readonly IntPtr _hwnd;
    private readonly int _ownerThreadId;
    private readonly Func<float> _dpiScaleProvider;
    private readonly Action<MacDragEventArgs>? _onDragEnter;
    private readonly Action<MacDragEventArgs>? _onDragOver;
    private readonly Action? _onDragLeave;
    private readonly Action<MacDragEventArgs>? _onDrop;
    private readonly Action<MacPoint, IReadOnlyList<string>>? _onFilesDropped;
    private readonly Action<MacPoint, Win32OleDropData>? _onRichDataDropped;
    private readonly IReadOnlyCollection<string>? _customFormats;

    private MacDataObject? _currentData;
    private bool _registered;
    private bool _oleInitializedByTarget;
    private volatile bool _detached;

    /// <summary>
    /// Raised when an OLE drop completes with non-empty rich payload data.
    /// </summary>
    public event Action<MacPoint, Win32OleDropData>? RichDataDropped;

    private Win32OleDropTarget(
        IntPtr hwnd,
        Func<float> dpiScaleProvider,
        Action<MacDragEventArgs>? onDragEnter,
        Action<MacDragEventArgs>? onDragOver,
        Action? onDragLeave,
        Action<MacDragEventArgs>? onDrop,
        Action<MacPoint, IReadOnlyList<string>>? onFilesDropped = null,
        Action<MacPoint, Win32OleDropData>? onRichDataDropped = null,
        IReadOnlyCollection<string>? customFormats = null)
        : base(Win32OleDragDrop.IidDropTarget)
    {
        _hwnd = hwnd;
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _dpiScaleProvider = dpiScaleProvider;
        _onDragEnter = onDragEnter;
        _onDragOver = onDragOver;
        _onDragLeave = onDragLeave;
        _onDrop = onDrop;
        _onFilesDropped = onFilesDropped;
        _onRichDataDropped = onRichDataDropped;
        _customFormats = customFormats;

#if NET8_0_OR_GREATER
        InitializeStaticVtable(s_vtablePtr);
#else
        InitializeVtable(
            BindSlot<DragEnterDelegate>(DragEnterImpl),
            BindSlot<DragOverDelegate>(DragOverImpl),
            BindSlot<DragLeaveDelegate>(DragLeaveImpl),
            BindSlot<DropDelegate>(DropImpl));
#endif
    }

    internal static bool TryCreateAndRegister(
        IntPtr hwnd,
        Func<float> dpiScaleProvider,
        Action<MacDragEventArgs> onDragEnter,
        Action<MacDragEventArgs> onDragOver,
        Action onDragLeave,
        Action<MacDragEventArgs> onDrop,
        out Win32OleDropTarget? dropTarget) =>
        TryCreateAndRegisterCore(
            hwnd,
            dpiScaleProvider,
            onDragEnter,
            onDragOver,
            onDragLeave,
            onDrop,
            onFilesDropped: null,
            onRichDataDropped: null,
            customFormats: null,
            out dropTarget);

    internal static bool TryCreateAndRegister(
        IntPtr hwnd,
        Func<float> dpiScaleProvider,
        Action<MacDragEventArgs> onDragEnter,
        Action<MacDragEventArgs> onDragOver,
        Action onDragLeave,
        Action<MacDragEventArgs> onDrop,
        out Win32OleDropTarget? dropTarget,
        Action<MacPoint, Win32OleDropData>? onRichDataDropped,
        IReadOnlyCollection<string>? customFormats = null) =>
        TryCreateAndRegisterCore(
            hwnd,
            dpiScaleProvider,
            onDragEnter,
            onDragOver,
            onDragLeave,
            onDrop,
            onFilesDropped: null,
            onRichDataDropped,
            customFormats,
            out dropTarget);

    internal static bool TryCreateAndRegister(
        IntPtr hwnd,
        Func<float> dpiScaleProvider,
        Action<MacPoint, IReadOnlyList<string>>? onFilesDropped,
        out Win32OleDropTarget? dropTarget,
        Action<MacPoint, Win32OleDropData>? onRichDataDropped = null,
        IReadOnlyCollection<string>? customFormats = null) =>
        TryCreateAndRegisterCore(
            hwnd,
            dpiScaleProvider,
            onDragEnter: null,
            onDragOver: null,
            onDragLeave: null,
            onDrop: null,
            onFilesDropped,
            onRichDataDropped,
            customFormats,
            out dropTarget);

    private static bool TryCreateAndRegisterCore(
        IntPtr hwnd,
        Func<float> dpiScaleProvider,
        Action<MacDragEventArgs>? onDragEnter,
        Action<MacDragEventArgs>? onDragOver,
        Action? onDragLeave,
        Action<MacDragEventArgs>? onDrop,
        Action<MacPoint, IReadOnlyList<string>>? onFilesDropped,
        Action<MacPoint, Win32OleDropData>? onRichDataDropped,
        IReadOnlyCollection<string>? customFormats,
        out Win32OleDropTarget? dropTarget)
    {
        dropTarget = null;
        if (!PlatformInfo.IsWindows || hwnd == IntPtr.Zero)
            return false;

        Win32OleDropTarget? candidate = null;
        try
        {
            candidate = new Win32OleDropTarget(
                hwnd,
                dpiScaleProvider,
                onDragEnter,
                onDragOver,
                onDragLeave,
                onDrop,
                onFilesDropped,
                onRichDataDropped,
                customFormats);
            int hr = Win32Native.RegisterDragDrop(hwnd, candidate.ComPointer);

            if (hr == Win32Native.CO_E_NOTINITIALIZED || hr == Win32Native.E_OUTOFMEMORY)
            {
                int oleHr = Win32Native.OleInitialize(IntPtr.Zero);
                if (oleHr == Win32Native.S_OK || oleHr == Win32Native.S_FALSE)
                {
                    candidate._oleInitializedByTarget = true;
                    hr = Win32Native.RegisterDragDrop(hwnd, candidate.ComPointer);
                }
            }

            if (hr >= 0)
            {
                candidate._registered = true;
                dropTarget = candidate;
                return true;
            }

            candidate.Dispose();
            return false;
        }
        catch
        {
            candidate?.Dispose();
            return false;
        }
    }

    public void Dispose()
    {
        if (_detached)
            return;

        _detached = true;
        _currentData = null;

        if (_registered && _hwnd != IntPtr.Zero && PlatformInfo.IsWindows)
        {
            _registered = false;
            try
            {
                if (Win32Native.IsWindow(_hwnd))
                    Win32Native.RevokeDragDrop(_hwnd);
            }
            catch
            {
                // Ignore OLE revoke failures during teardown.
            }
        }

        ReleaseOwnerRef();

        if (_oleInitializedByTarget && Environment.CurrentManagedThreadId == _ownerThreadId)
        {
            _oleInitializedByTarget = false;
            try
            {
                Win32Native.OleUninitialize();
            }
            catch
            {
                // Ignore OLE teardown failures.
            }
        }
    }

#if NET8_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int DragEnterNative(
        IntPtr self,
        IntPtr pDataObj,
        uint grfKeyState,
        Win32Native.POINTL pt,
        IntPtr pdwEffect)
    {
        try
        {
            Win32OleDropTarget? instance = TryGetManagedInstance<Win32OleDropTarget>(self);
            if (instance == null)
            {
                WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
                return Win32Native.S_OK;
            }

            return instance.DragEnterImpl(self, pDataObj, grfKeyState, pt, pdwEffect);
        }
        catch
        {
            WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
            return Win32Native.S_OK;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int DragOverNative(
        IntPtr self,
        uint grfKeyState,
        Win32Native.POINTL pt,
        IntPtr pdwEffect)
    {
        try
        {
            Win32OleDropTarget? instance = TryGetManagedInstance<Win32OleDropTarget>(self);
            if (instance == null)
            {
                WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
                return Win32Native.S_OK;
            }

            return instance.DragOverImpl(self, grfKeyState, pt, pdwEffect);
        }
        catch
        {
            WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
            return Win32Native.S_OK;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int DragLeaveNative(IntPtr self)
    {
        try
        {
            Win32OleDropTarget? instance = TryGetManagedInstance<Win32OleDropTarget>(self);
            return instance != null ? instance.DragLeaveImpl(self) : Win32Native.S_OK;
        }
        catch
        {
            return Win32Native.S_OK;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int DropNative(
        IntPtr self,
        IntPtr pDataObj,
        uint grfKeyState,
        Win32Native.POINTL pt,
        IntPtr pdwEffect)
    {
        try
        {
            Win32OleDropTarget? instance = TryGetManagedInstance<Win32OleDropTarget>(self);
            if (instance == null)
            {
                WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
                return Win32Native.S_OK;
            }

            return instance.DropImpl(self, pDataObj, grfKeyState, pt, pdwEffect);
        }
        catch
        {
            WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
            return Win32Native.S_OK;
        }
    }
#endif

    private int DragEnterImpl(IntPtr self, IntPtr pDataObj, uint grfKeyState, Win32Native.POINTL pt, IntPtr pdwEffect)
    {
        try
        {
            if (_detached)
            {
                WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
                return Win32Native.S_OK;
            }

            uint rawAllowed = ReadEffect(pdwEffect);
            MacDragDropEffects allowed = Win32OleDragDrop.FromOleEffects(rawAllowed);
            MacDataObject data = Win32OleDragDrop.ExtractPreviewDataObject(pDataObj, _customFormats);
            _currentData = data;

            var args = new MacDragEventArgs(
                ScreenToClientDip(pt),
                data,
                allowed,
                Win32OleDragDrop.ExtractKeyModifiers(grfKeyState),
                sourceElement: null,
                isExternalOsDrag: true);

            _onDragEnter?.Invoke(args);
            ApplyCallbackFallbackEffect(args);
            WriteEffect(pdwEffect, Win32OleDragDrop.ToOleEffects(args.Effects & allowed));
            return Win32Native.S_OK;
        }
        catch
        {
            WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
            return Win32Native.S_OK;
        }
    }

    private int DragOverImpl(IntPtr self, uint grfKeyState, Win32Native.POINTL pt, IntPtr pdwEffect)
    {
        try
        {
            if (_detached)
            {
                WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
                return Win32Native.S_OK;
            }

            uint rawAllowed = ReadEffect(pdwEffect);
            MacDragDropEffects allowed = Win32OleDragDrop.FromOleEffects(rawAllowed);
            MacDataObject data = _currentData ?? new MacDataObject();

            var args = new MacDragEventArgs(
                ScreenToClientDip(pt),
                data,
                allowed,
                Win32OleDragDrop.ExtractKeyModifiers(grfKeyState),
                sourceElement: null,
                isExternalOsDrag: true);

            _onDragOver?.Invoke(args);
            ApplyCallbackFallbackEffect(args);
            WriteEffect(pdwEffect, Win32OleDragDrop.ToOleEffects(args.Effects & allowed));
            return Win32Native.S_OK;
        }
        catch
        {
            WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
            return Win32Native.S_OK;
        }
    }

    private int DragLeaveImpl(IntPtr self)
    {
        try
        {
            _currentData = null;
            if (!_detached)
                _onDragLeave?.Invoke();
        }
        catch
        {
            // Swallow managed exceptions across COM boundaries.
        }

        return Win32Native.S_OK;
    }

    private int DropImpl(IntPtr self, IntPtr pDataObj, uint grfKeyState, Win32Native.POINTL pt, IntPtr pdwEffect)
    {
        try
        {
            if (_detached)
            {
                _currentData = null;
                WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
                return Win32Native.S_OK;
            }

            uint rawAllowed = ReadEffect(pdwEffect);
            MacDragDropEffects allowed = Win32OleDragDrop.FromOleEffects(rawAllowed);
            MacPoint dropPos = ScreenToClientDip(pt);

            Win32OleDropData dropData = Win32OleDragDrop.ExtractDropData(pDataObj, _customFormats);
            MacDataObject extracted = dropData.ToMacDataObject();
            MacDataObject? preview = _currentData;
            _currentData = null;

            MacDataObject data;
            if (preview != null && !extracted.IsEmpty)
            {
                // Hydrate the preview MacDataObject in-place so MacDragDropManager.ActiveData
                // (which retained the DragEnter reference) receives the full drop payload.
                HydratePreviewDataObject(preview, extracted);
                data = preview;
            }
            else
            {
                data = !extracted.IsEmpty ? extracted : (preview ?? extracted);
            }

            var args = new MacDragEventArgs(
                dropPos,
                data,
                allowed,
                Win32OleDragDrop.ExtractKeyModifiers(grfKeyState),
                sourceElement: null,
                isExternalOsDrag: true);

            _onDrop?.Invoke(args);

            if (_onFilesDropped != null && dropData.Files.Count > 0)
            {
                _onFilesDropped(dropPos, dropData.Files);
                if (args.Effects == MacDragDropEffects.None)
                    args.Effects = ResolvePreferredDropEffect(allowed);
            }

            if (!dropData.IsEmpty)
            {
                Action<MacPoint, Win32OleDropData>? richEvent = RichDataDropped;
                if (_onRichDataDropped != null || richEvent != null)
                {
                    _onRichDataDropped?.Invoke(dropPos, dropData);
                    richEvent?.Invoke(dropPos, dropData);
                    if (args.Effects == MacDragDropEffects.None)
                        args.Effects = ResolvePreferredDropEffect(allowed);
                }
            }

            WriteEffect(pdwEffect, Win32OleDragDrop.ToOleEffects(args.Effects & allowed));
            return Win32Native.S_OK;
        }
        catch
        {
            _currentData = null;
            WriteEffect(pdwEffect, Win32Native.DROPEFFECT_NONE);
            return Win32Native.S_OK;
        }
    }

    private void ApplyCallbackFallbackEffect(MacDragEventArgs args)
    {
        if (args.Handled || args.Effects != MacDragDropEffects.None)
            return;

        bool hasRichSubscriber = _onRichDataDropped != null || RichDataDropped != null;
        if ((hasRichSubscriber && !args.Data.IsEmpty) ||
            (_onFilesDropped != null && args.Data.Files is { Count: > 0 }))
        {
            args.Effects = ResolvePreferredDropEffect(args.AllowedEffects);
        }
    }

    private static MacDragDropEffects ResolvePreferredDropEffect(MacDragDropEffects allowed)
    {
        if ((allowed & MacDragDropEffects.Copy) != 0)
            return MacDragDropEffects.Copy;
        if ((allowed & MacDragDropEffects.Move) != 0)
            return MacDragDropEffects.Move;
        if ((allowed & MacDragDropEffects.Link) != 0)
            return MacDragDropEffects.Link;
        return MacDragDropEffects.None;
    }

    private static void HydratePreviewDataObject(MacDataObject target, MacDataObject full)
    {
        if (full.Files is { Count: > 0 })
            target.Files = full.Files;
        else if (target.Files is { Count: 0 })
            target.Files = null;

        if (full.Text != null)
            target.Text = full.Text;
        else if (target.Text is { Length: 0 })
            target.Text = null;

        if (!string.IsNullOrEmpty(full.Html))
            target.Html = full.Html;
        else if (target.Html is { Length: 0 })
            target.Html = null;

        if (!string.IsNullOrEmpty(full.Rtf))
            target.Rtf = full.Rtf;
        else if (target.Rtf is { Length: 0 })
            target.Rtf = null;

        if (full.Image != null)
            target.Image = full.Image;
        else if (target.GetData(MacDataFormats.ImagePng) is byte[] emptyImageSentinel && emptyImageSentinel.Length == 0)
            target.SetData(MacDataFormats.ImagePng, null);

        List<string>? staleCustomKeys = null;
        foreach (string existingFormat in target.Formats)
        {
            if (Win32OleDragDrop.IsStandardMacDataFormat(existingFormat))
                continue;

            if (!full.ContainsFormat(existingFormat) &&
                target.GetData(existingFormat) is byte[] sentinel &&
                sentinel.Length == 0)
            {
                staleCustomKeys ??= new List<string>();
                staleCustomKeys.Add(existingFormat);
            }
        }

        if (staleCustomKeys != null)
        {
            for (int i = 0; i < staleCustomKeys.Count; i++)
                target.SetData(staleCustomKeys[i], null);
        }

        foreach (string format in full.Formats)
        {
            if (Win32OleDragDrop.IsStandardMacDataFormat(format))
                continue;

            object? payload = full.GetData(format);
            if (payload != null)
                target.SetData(format, payload);
        }
    }

    private MacPoint ScreenToClientDip(Win32Native.POINTL screenPt)
    {
        var pt = new Win32Native.POINT { X = screenPt.X, Y = screenPt.Y };
        if (_hwnd != IntPtr.Zero)
            Win32Native.ScreenToClient(_hwnd, ref pt);

        float scale = _dpiScaleProvider();
        if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f)
            scale = 1f;

        return new MacPoint(pt.X / scale, pt.Y / scale);
    }

    private static uint ReadEffect(IntPtr pdwEffect) =>
        pdwEffect != IntPtr.Zero ? unchecked((uint)Marshal.ReadInt32(pdwEffect)) : Win32Native.DROPEFFECT_NONE;

    private static void WriteEffect(IntPtr pdwEffect, uint effect)
    {
        if (pdwEffect != IntPtr.Zero)
            Marshal.WriteInt32(pdwEffect, unchecked((int)effect));
    }
}

/// <summary>
/// Manual COM vtable <c>IDropSource</c> implementation used by outbound <c>ole32.dll!DoDragDrop</c>.
/// </summary>
internal sealed class Win32OleDropSource : Win32ManualComObject
{
    private const uint OleMouseButtonsMask =
        Win32Native.MK_LBUTTON | Win32Native.MK_RBUTTON | Win32Native.MK_MBUTTON;

#if NET8_0_OR_GREATER
    private static readonly IntPtr s_vtablePtr = CreateVtable();

    private static unsafe IntPtr CreateVtable()
    {
        IntPtr* vtable = AllocateStaticVtable(typeof(Win32OleDropSource), 2);
        vtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int, uint, int>)&QueryContinueDragNative;
        vtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, int>)&GiveFeedbackNative;
        return (IntPtr)vtable;
    }
#else
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryContinueDragDelegate(IntPtr self, int fEscapePressed, uint grfKeyState);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GiveFeedbackDelegate(IntPtr self, uint dwEffect);
#endif

    private uint _initialDragButton;

    internal Win32OleDropSource(uint initialDragButton = 0u)
        : base(Win32OleDragDrop.IidDropSource)
    {
        _initialDragButton = initialDragButton & OleMouseButtonsMask;
#if NET8_0_OR_GREATER
        InitializeStaticVtable(s_vtablePtr);
#else
        InitializeVtable(
            BindSlot<QueryContinueDragDelegate>(QueryContinueDragImpl),
            BindSlot<GiveFeedbackDelegate>(GiveFeedbackImpl));
#endif
    }

    internal int QueryContinueDrag(int fEscapePressed, uint grfKeyState)
    {
        if (fEscapePressed != 0)
            return Win32Native.DRAGDROP_S_CANCEL;

        uint pressedButtons = grfKeyState & OleMouseButtonsMask;

        // Pressing multiple mouse buttons simultaneously (e.g. right-click during a left-button drag)
        // cancels the OLE drag operation per IDropSource::QueryContinueDrag specification.
        if ((pressedButtons & (pressedButtons - 1u)) != 0u)
            return Win32Native.DRAGDROP_S_CANCEL;

        if (_initialDragButton == 0u)
        {
            if (pressedButtons == 0u)
                return Win32Native.DRAGDROP_S_DROP;

            // Latch whichever single button initiated the drag (left, right, or middle) so
            // middle/right drags continue cleanly instead of dropping on tick 1.
            _initialDragButton = pressedButtons;
            return Win32Native.S_OK;
        }

        // Any unexpected mouse button pressed during the drag cancels per OLE specification.
        if ((pressedButtons & ~_initialDragButton) != 0u)
            return Win32Native.DRAGDROP_S_CANCEL;

        if ((pressedButtons & _initialDragButton) == 0u)
            return Win32Native.DRAGDROP_S_DROP;

        return Win32Native.S_OK;
    }

#if NET8_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int QueryContinueDragNative(IntPtr self, int fEscapePressed, uint grfKeyState)
    {
        try
        {
            Win32OleDropSource? instance = TryGetManagedInstance<Win32OleDropSource>(self);
            return instance != null
                ? instance.QueryContinueDrag(fEscapePressed, grfKeyState)
                : Win32Native.DRAGDROP_S_CANCEL;
        }
        catch
        {
            return Win32Native.DRAGDROP_S_CANCEL;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int GiveFeedbackNative(IntPtr self, uint dwEffect) =>
        Win32Native.DRAGDROP_S_USEDEFAULTCURSORS;
#else
    private int QueryContinueDragImpl(IntPtr self, int fEscapePressed, uint grfKeyState) =>
        QueryContinueDrag(fEscapePressed, grfKeyState);

    private int GiveFeedbackImpl(IntPtr self, uint dwEffect) =>
        Win32Native.DRAGDROP_S_USEDEFAULTCURSORS;
#endif
}

/// <summary>
/// Manual COM vtable <c>IDataObject</c> implementation exposing <c>CF_UNICODETEXT</c>, <c>CF_HDROP</c>,
/// <c>"HTML Format"</c>, <c>"Rich Text Format"</c>, <c>"PNG"</c>, <c>CF_DIB</c>, and custom registered formats
/// for outbound <c>ole32.dll!DoDragDrop</c> sessions.
/// </summary>
internal sealed class Win32OleDataObject : Win32ManualComObject
{
#if NET8_0_OR_GREATER
    private static readonly IntPtr s_vtablePtr = CreateVtable();

    private static unsafe IntPtr CreateVtable()
    {
        IntPtr* vtable = AllocateStaticVtable(typeof(Win32OleDataObject), 9);
        vtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Win32Native.FORMATETC*, Win32Native.STGMEDIUM*, int>)&GetDataNative;
        vtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Win32Native.FORMATETC*, Win32Native.STGMEDIUM*, int>)&GetDataHereNative;
        vtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Win32Native.FORMATETC*, int>)&QueryGetDataNative;
        vtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Win32Native.FORMATETC*, Win32Native.FORMATETC*, int>)&GetCanonicalFormatEtcNative;
        vtable[7] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Win32Native.FORMATETC*, Win32Native.STGMEDIUM*, int, int>)&SetDataNative;
        vtable[8] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int>)&EnumFormatEtcNative;
        vtable[9] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Win32Native.FORMATETC*, uint, IntPtr, IntPtr, int>)&DAdviseNative;
        vtable[10] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, int>)&DUnadviseNative;
        vtable[11] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)&EnumDAdviseNative;
        return (IntPtr)vtable;
    }
#else
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDataDelegate(IntPtr self, ref Win32Native.FORMATETC pformatetcIn, out Win32Native.STGMEDIUM pmedium);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDataHereDelegate(IntPtr self, ref Win32Native.FORMATETC pformatetc, ref Win32Native.STGMEDIUM pmedium);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int QueryGetDataDelegate(IntPtr self, ref Win32Native.FORMATETC pformatetc);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetCanonicalFormatEtcDelegate(IntPtr self, ref Win32Native.FORMATETC pformatectIn, out Win32Native.FORMATETC pformatetcOut);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SetDataDelegate(IntPtr self, ref Win32Native.FORMATETC pformatetc, ref Win32Native.STGMEDIUM pmedium, int fRelease);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumFormatEtcDelegate(IntPtr self, uint dwDirection, IntPtr ppenumFormatEtc);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DAdviseDelegate(IntPtr self, ref Win32Native.FORMATETC pformatetc, uint advf, IntPtr pAdvSink, IntPtr pdwConnection);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DUnadviseDelegate(IntPtr self, uint dwConnection);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumDAdviseDelegate(IntPtr self, IntPtr ppenumAdvise);
#endif

    private readonly string? _text;
    private readonly string? _html;
    private readonly string? _rtf;
    private readonly byte[]? _pngBytes;
    private readonly byte[]? _dibBytes;
    private readonly IReadOnlyList<string>? _files;
    private readonly ushort _cfHtml;
    private readonly ushort _cfRtf;
    private readonly ushort _cfPng;
    private readonly Dictionary<ushort, byte[]>? _customPayloads;
    private readonly Win32Native.FORMATETC[] _formats;

    internal Win32OleDataObject(MacDataObject data)
        : base(Win32OleDragDrop.IidDataObject)
    {
        _text = data.Text;
        _html = data.Html;
        _rtf = data.Rtf;
        _files = data.Files is { Count: > 0 } ? new List<string>(data.Files) : null;
        _cfHtml = _html != null ? Win32OleDragDrop.GetHtmlClipboardFormat() : (ushort)0;
        _cfRtf = _rtf != null ? Win32OleDragDrop.GetRtfClipboardFormat() : (ushort)0;

        if (data.Image != null)
        {
            Win32OleDragDrop.EncodeImageToPngAndDib(data.Image, out _pngBytes, out _dibBytes);
            _cfPng = _pngBytes != null ? Win32OleDragDrop.GetPngClipboardFormat() : (ushort)0;
        }

        var formatList = new List<Win32Native.FORMATETC>(6);
        var addedFormatIds = new HashSet<ushort>();

        if (_files != null && _files.Count > 0)
        {
            ushort cf = unchecked((ushort)Win32Native.CF_HDROP);
            if (addedFormatIds.Add(cf))
                formatList.Add(CreateHGlobalFormatEtc(cf));
        }

        if (_text != null)
        {
            ushort cf = unchecked((ushort)Win32Native.CF_UNICODETEXT);
            if (addedFormatIds.Add(cf))
                formatList.Add(CreateHGlobalFormatEtc(cf));
        }

        if (_html != null && _cfHtml != 0 && addedFormatIds.Add(_cfHtml))
            formatList.Add(CreateHGlobalFormatEtc(_cfHtml));

        if (_rtf != null && _cfRtf != 0 && addedFormatIds.Add(_cfRtf))
            formatList.Add(CreateHGlobalFormatEtc(_cfRtf));

        if (_pngBytes != null && _cfPng != 0 && addedFormatIds.Add(_cfPng))
            formatList.Add(CreateHGlobalFormatEtc(_cfPng));

        if (_dibBytes != null && addedFormatIds.Add(Win32OleDragDrop.CfDib))
            formatList.Add(CreateHGlobalFormatEtc(Win32OleDragDrop.CfDib));

        foreach (string formatName in data.Formats)
        {
            if (Win32OleDragDrop.IsStandardMacDataFormat(formatName))
                continue;

            object? rawValue = data.GetData(formatName);
            byte[]? payloadBytes = null;
            if (rawValue is byte[] rawBytes && rawBytes.Length > 0)
            {
                payloadBytes = new byte[rawBytes.Length];
                Buffer.BlockCopy(rawBytes, 0, payloadBytes, 0, rawBytes.Length);
            }
            else if (rawValue is string customText && customText.Length > 0)
            {
                payloadBytes = Encoding.UTF8.GetBytes(customText);
            }

            if (payloadBytes == null)
                continue;

            ushort cfCustom = Win32OleDragDrop.GetOrRegisterClipboardFormat(formatName, trackAsCustom: false);
            if (cfCustom != 0 && addedFormatIds.Add(cfCustom))
            {
                _customPayloads ??= new Dictionary<ushort, byte[]>();
                _customPayloads[cfCustom] = payloadBytes;
                formatList.Add(CreateHGlobalFormatEtc(cfCustom));
            }
        }

        _formats = formatList.ToArray();

#if NET8_0_OR_GREATER
        InitializeStaticVtable(s_vtablePtr);
#else
        InitializeVtable(
            BindSlot<GetDataDelegate>(GetDataImpl),
            BindSlot<GetDataHereDelegate>(GetDataHereImpl),
            BindSlot<QueryGetDataDelegate>(QueryGetDataImpl),
            BindSlot<GetCanonicalFormatEtcDelegate>(GetCanonicalFormatEtcImpl),
            BindSlot<SetDataDelegate>(SetDataImpl),
            BindSlot<EnumFormatEtcDelegate>(EnumFormatEtcImpl),
            BindSlot<DAdviseDelegate>(DAdviseImpl),
            BindSlot<DUnadviseDelegate>(DUnadviseImpl),
            BindSlot<EnumDAdviseDelegate>(EnumDAdviseImpl));
#endif
    }

#if NET8_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int GetDataNative(
        IntPtr self,
        Win32Native.FORMATETC* pformatetcIn,
        Win32Native.STGMEDIUM* pmedium)
    {
        if (pmedium == null)
            return Win32Native.E_POINTER;

        *pmedium = default;
        if (pformatetcIn == null)
            return Win32Native.E_POINTER;

        try
        {
            Win32OleDataObject? instance = TryGetManagedInstance<Win32OleDataObject>(self);
            if (instance == null)
                return Win32Native.E_UNEXPECTED;

            Win32Native.FORMATETC formatIn = *pformatetcIn;
            int hr = instance.GetDataImpl(self, ref formatIn, out Win32Native.STGMEDIUM medium);
            *pmedium = medium;
            return hr;
        }
        catch
        {
            *pmedium = default;
            return Win32Native.E_UNEXPECTED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int GetDataHereNative(
        IntPtr self,
        Win32Native.FORMATETC* pformatetc,
        Win32Native.STGMEDIUM* pmedium) =>
        Win32Native.E_NOTIMPL;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int QueryGetDataNative(IntPtr self, Win32Native.FORMATETC* pformatetc)
    {
        if (pformatetc == null)
            return Win32Native.E_POINTER;

        try
        {
            Win32OleDataObject? instance = TryGetManagedInstance<Win32OleDataObject>(self);
            if (instance == null)
                return Win32Native.E_UNEXPECTED;

            Win32Native.FORMATETC formatIn = *pformatetc;
            return instance.QueryGetDataImpl(self, ref formatIn);
        }
        catch
        {
            return Win32Native.E_UNEXPECTED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int GetCanonicalFormatEtcNative(
        IntPtr self,
        Win32Native.FORMATETC* pformatetcIn,
        Win32Native.FORMATETC* pformatetcOut)
    {
        if (pformatetcOut == null)
            return Win32Native.E_POINTER;

        *pformatetcOut = default;
        if (pformatetcIn == null)
            return Win32Native.E_POINTER;

        try
        {
            Win32OleDataObject? instance = TryGetManagedInstance<Win32OleDataObject>(self);
            if (instance == null)
                return Win32Native.E_UNEXPECTED;

            Win32Native.FORMATETC formatIn = *pformatetcIn;
            int hr = instance.GetCanonicalFormatEtcImpl(self, ref formatIn, out Win32Native.FORMATETC formatOut);
            *pformatetcOut = formatOut;
            return hr;
        }
        catch
        {
            *pformatetcOut = default;
            return Win32Native.E_UNEXPECTED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int SetDataNative(
        IntPtr self,
        Win32Native.FORMATETC* pformatetc,
        Win32Native.STGMEDIUM* pmedium,
        int fRelease) =>
        Win32Native.E_NOTIMPL;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int EnumFormatEtcNative(IntPtr self, uint dwDirection, IntPtr ppenumFormatEtc)
    {
        if (ppenumFormatEtc == IntPtr.Zero)
            return Win32Native.E_POINTER;

        try
        {
            Win32OleDataObject? instance = TryGetManagedInstance<Win32OleDataObject>(self);
            if (instance == null)
            {
                Marshal.WriteIntPtr(ppenumFormatEtc, IntPtr.Zero);
                return Win32Native.E_UNEXPECTED;
            }

            return instance.EnumFormatEtcImpl(self, dwDirection, ppenumFormatEtc);
        }
        catch
        {
            Marshal.WriteIntPtr(ppenumFormatEtc, IntPtr.Zero);
            return Win32Native.E_UNEXPECTED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe int DAdviseNative(
        IntPtr self,
        Win32Native.FORMATETC* pformatetc,
        uint advf,
        IntPtr pAdvSink,
        IntPtr pdwConnection)
    {
        if (pdwConnection != IntPtr.Zero)
            Marshal.WriteInt32(pdwConnection, 0);
        return Win32Native.OLE_E_ADVISENOTSUPPORTED;
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int DUnadviseNative(IntPtr self, uint dwConnection) =>
        Win32Native.OLE_E_ADVISENOTSUPPORTED;

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int EnumDAdviseNative(IntPtr self, IntPtr ppenumAdvise)
    {
        if (ppenumAdvise != IntPtr.Zero)
            Marshal.WriteIntPtr(ppenumAdvise, IntPtr.Zero);
        return Win32Native.OLE_E_ADVISENOTSUPPORTED;
    }
#endif

    private int GetDataImpl(IntPtr self, ref Win32Native.FORMATETC formatIn, out Win32Native.STGMEDIUM medium)
    {
        medium = default;
        try
        {
            int checkHr = ValidateFormatEtc(ref formatIn);
            if (checkHr != Win32Native.S_OK)
                return checkHr;

            IntPtr hGlobal = IntPtr.Zero;
            if (formatIn.cfFormat == Win32Native.CF_UNICODETEXT && _text != null)
            {
                hGlobal = Win32OleDragDrop.AllocateUnicodeTextHGlobal(_text);
            }
            else if (formatIn.cfFormat == Win32Native.CF_HDROP && _files != null && _files.Count > 0)
            {
                hGlobal = Win32OleDragDrop.AllocateHDropHGlobal(_files);
            }
            else if (_cfHtml != 0 && formatIn.cfFormat == _cfHtml && _html != null)
            {
                hGlobal = Win32OleDragDrop.AllocateBytesHGlobal(Win32OleDragDrop.BuildCfHtmlPayload(_html));
            }
            else if (_cfRtf != 0 && formatIn.cfFormat == _cfRtf && _rtf != null)
            {
                hGlobal = Win32OleDragDrop.AllocateNullTerminatedUtf8HGlobal(_rtf);
            }
            else if (_cfPng != 0 && formatIn.cfFormat == _cfPng && _pngBytes != null)
            {
                hGlobal = Win32OleDragDrop.AllocateBytesHGlobal(_pngBytes);
            }
            else if (formatIn.cfFormat == Win32OleDragDrop.CfDib && _dibBytes != null)
            {
                hGlobal = Win32OleDragDrop.AllocateBytesHGlobal(_dibBytes);
            }
            else if (_customPayloads != null &&
                     _customPayloads.TryGetValue(formatIn.cfFormat, out byte[]? customBytes) &&
                     customBytes != null)
            {
                hGlobal = Win32OleDragDrop.AllocateBytesHGlobal(customBytes);
            }
            else
            {
                return Win32Native.DV_E_FORMATETC;
            }

            if (hGlobal == IntPtr.Zero)
                return Win32Native.E_OUTOFMEMORY;

            medium = new Win32Native.STGMEDIUM
            {
                tymed = Win32Native.TYMED_HGLOBAL,
                unionmember = hGlobal,
                pUnkForRelease = IntPtr.Zero
            };
            return Win32Native.S_OK;
        }
        catch
        {
            medium = default;
            return Win32Native.E_UNEXPECTED;
        }
    }

    private int QueryGetDataImpl(IntPtr self, ref Win32Native.FORMATETC formatIn)
    {
        try
        {
            int checkHr = ValidateFormatEtc(ref formatIn);
            if (checkHr != Win32Native.S_OK)
                return checkHr;

            if ((formatIn.cfFormat == Win32Native.CF_UNICODETEXT && _text != null) ||
                (formatIn.cfFormat == Win32Native.CF_HDROP && _files != null && _files.Count > 0) ||
                (_cfHtml != 0 && formatIn.cfFormat == _cfHtml && _html != null) ||
                (_cfRtf != 0 && formatIn.cfFormat == _cfRtf && _rtf != null) ||
                (_cfPng != 0 && formatIn.cfFormat == _cfPng && _pngBytes != null) ||
                (formatIn.cfFormat == Win32OleDragDrop.CfDib && _dibBytes != null) ||
                (_customPayloads != null && _customPayloads.ContainsKey(formatIn.cfFormat)))
            {
                return Win32Native.S_OK;
            }

            return Win32Native.DV_E_FORMATETC;
        }
        catch
        {
            return Win32Native.E_UNEXPECTED;
        }
    }

    private int GetCanonicalFormatEtcImpl(IntPtr self, ref Win32Native.FORMATETC formatIn, out Win32Native.FORMATETC formatOut)
    {
        formatOut = formatIn;
        formatOut.ptd = IntPtr.Zero;
        return Win32OleDragDrop.DataSSameFormatEtc;
    }

    private int EnumFormatEtcImpl(IntPtr self, uint dwDirection, IntPtr ppenumFormatEtc)
    {
        if (ppenumFormatEtc == IntPtr.Zero)
            return Win32Native.E_POINTER;

        Marshal.WriteIntPtr(ppenumFormatEtc, IntPtr.Zero);
        if (dwDirection != Win32Native.DATADIR_GET)
            return Win32Native.E_NOTIMPL;

        try
        {
            var enumerator = new Win32OleEnumFormatEtc(_formats, 0);
            Marshal.WriteIntPtr(ppenumFormatEtc, enumerator.ComPointer);
            return Win32Native.S_OK;
        }
        catch
        {
            return Win32Native.E_OUTOFMEMORY;
        }
    }

#if !NET8_0_OR_GREATER
    private int GetDataHereImpl(IntPtr self, ref Win32Native.FORMATETC formatIn, ref Win32Native.STGMEDIUM medium) =>
        Win32Native.E_NOTIMPL;

    private int SetDataImpl(IntPtr self, ref Win32Native.FORMATETC formatIn, ref Win32Native.STGMEDIUM medium, int fRelease) =>
        Win32Native.E_NOTIMPL;

    private int DAdviseImpl(IntPtr self, ref Win32Native.FORMATETC formatIn, uint advf, IntPtr pAdvSink, IntPtr pdwConnection)
    {
        if (pdwConnection != IntPtr.Zero)
            Marshal.WriteInt32(pdwConnection, 0);
        return Win32Native.OLE_E_ADVISENOTSUPPORTED;
    }

    private int DUnadviseImpl(IntPtr self, uint dwConnection) =>
        Win32Native.OLE_E_ADVISENOTSUPPORTED;

    private int EnumDAdviseImpl(IntPtr self, IntPtr ppenumAdvise)
    {
        if (ppenumAdvise != IntPtr.Zero)
            Marshal.WriteIntPtr(ppenumAdvise, IntPtr.Zero);
        return Win32Native.OLE_E_ADVISENOTSUPPORTED;
    }
#endif

    private static int ValidateFormatEtc(ref Win32Native.FORMATETC formatIn)
    {
        if (formatIn.dwAspect != Win32Native.DVASPECT_CONTENT)
            return Win32Native.DV_E_DVASPECT;
        if (formatIn.lindex != -1 && formatIn.lindex != 0)
            return Win32Native.DV_E_LINDEX;
        if ((formatIn.tymed & Win32Native.TYMED_HGLOBAL) == 0)
            return Win32Native.DV_E_TYMED;
        return Win32Native.S_OK;
    }

    private static Win32Native.FORMATETC CreateHGlobalFormatEtc(ushort cfFormat) => new()
    {
        cfFormat = cfFormat,
        ptd = IntPtr.Zero,
        dwAspect = Win32Native.DVASPECT_CONTENT,
        lindex = -1,
        tymed = Win32Native.TYMED_HGLOBAL
    };
}

/// <summary>
/// Manual COM vtable <c>IEnumFORMATETC</c> enumerator backing <see cref="Win32OleDataObject"/>.
/// </summary>
internal sealed class Win32OleEnumFormatEtc : Win32ManualComObject
{
#if NET8_0_OR_GREATER
    private static readonly IntPtr s_vtablePtr = CreateVtable();

    private static unsafe IntPtr CreateVtable()
    {
        IntPtr* vtable = AllocateStaticVtable(typeof(Win32OleEnumFormatEtc), 4);
        vtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)&NextNative;
        vtable[4] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, int>)&SkipNative;
        vtable[5] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int>)&ResetNative;
        vtable[6] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)&CloneNative;
        return (IntPtr)vtable;
    }
#else
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int NextDelegate(IntPtr self, uint celt, IntPtr rgelt, IntPtr pceltFetched);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int SkipDelegate(IntPtr self, uint celt);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ResetDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CloneDelegate(IntPtr self, IntPtr ppenum);
#endif

    private readonly Win32Native.FORMATETC[] _formats;
    private int _index;

    internal Win32OleEnumFormatEtc(Win32Native.FORMATETC[] formats, int startIndex)
        : base(Win32OleDragDrop.IidEnumFormatEtc)
    {
        _formats = formats;
        _index = startIndex;

#if NET8_0_OR_GREATER
        InitializeStaticVtable(s_vtablePtr);
#else
        InitializeVtable(
            BindSlot<NextDelegate>(NextImpl),
            BindSlot<SkipDelegate>(SkipImpl),
            BindSlot<ResetDelegate>(ResetImpl),
            BindSlot<CloneDelegate>(CloneImpl));
#endif
    }

#if NET8_0_OR_GREATER
    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int NextNative(IntPtr self, uint celt, IntPtr rgelt, IntPtr pceltFetched)
    {
        try
        {
            Win32OleEnumFormatEtc? instance = TryGetManagedInstance<Win32OleEnumFormatEtc>(self);
            if (instance == null)
            {
                if (pceltFetched != IntPtr.Zero)
                    Marshal.WriteInt32(pceltFetched, 0);
                return Win32Native.E_UNEXPECTED;
            }

            return instance.NextImpl(self, celt, rgelt, pceltFetched);
        }
        catch
        {
            if (pceltFetched != IntPtr.Zero)
                Marshal.WriteInt32(pceltFetched, 0);
            return Win32Native.E_UNEXPECTED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int SkipNative(IntPtr self, uint celt)
    {
        try
        {
            Win32OleEnumFormatEtc? instance = TryGetManagedInstance<Win32OleEnumFormatEtc>(self);
            return instance != null ? instance.SkipImpl(self, celt) : Win32Native.E_UNEXPECTED;
        }
        catch
        {
            return Win32Native.E_UNEXPECTED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int ResetNative(IntPtr self)
    {
        try
        {
            Win32OleEnumFormatEtc? instance = TryGetManagedInstance<Win32OleEnumFormatEtc>(self);
            return instance != null ? instance.ResetImpl(self) : Win32Native.E_UNEXPECTED;
        }
        catch
        {
            return Win32Native.E_UNEXPECTED;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int CloneNative(IntPtr self, IntPtr ppenum)
    {
        if (ppenum == IntPtr.Zero)
            return Win32Native.E_POINTER;

        try
        {
            Win32OleEnumFormatEtc? instance = TryGetManagedInstance<Win32OleEnumFormatEtc>(self);
            if (instance == null)
            {
                Marshal.WriteIntPtr(ppenum, IntPtr.Zero);
                return Win32Native.E_UNEXPECTED;
            }

            return instance.CloneImpl(self, ppenum);
        }
        catch
        {
            Marshal.WriteIntPtr(ppenum, IntPtr.Zero);
            return Win32Native.E_UNEXPECTED;
        }
    }
#endif

    private unsafe int NextImpl(IntPtr self, uint celt, IntPtr rgelt, IntPtr pceltFetched)
    {
        if (rgelt == IntPtr.Zero)
            return Win32Native.E_POINTER;
        if (celt > 1 && pceltFetched == IntPtr.Zero)
            return Win32Native.E_INVALIDARG;

        uint copied = 0;
        Win32Native.FORMATETC* dest = (Win32Native.FORMATETC*)rgelt.ToPointer();
        while (copied < celt && _index < _formats.Length)
        {
            dest[copied] = _formats[_index++];
            copied++;
        }

        if (pceltFetched != IntPtr.Zero)
            Marshal.WriteInt32(pceltFetched, unchecked((int)copied));

        return copied == celt ? Win32Native.S_OK : Win32Native.S_FALSE;
    }

    private int SkipImpl(IntPtr self, uint celt)
    {
        long target = _index + (long)celt;
        if (target > _formats.Length)
        {
            _index = _formats.Length;
            return Win32Native.S_FALSE;
        }

        _index = (int)target;
        return Win32Native.S_OK;
    }

    private int ResetImpl(IntPtr self)
    {
        _index = 0;
        return Win32Native.S_OK;
    }

    private int CloneImpl(IntPtr self, IntPtr ppenum)
    {
        if (ppenum == IntPtr.Zero)
            return Win32Native.E_POINTER;

        Marshal.WriteIntPtr(ppenum, IntPtr.Zero);
        try
        {
            var clone = new Win32OleEnumFormatEtc(_formats, _index);
            Marshal.WriteIntPtr(ppenum, clone.ComPointer);
            return Win32Native.S_OK;
        }
        catch
        {
            return Win32Native.E_OUTOFMEMORY;
        }
    }
}
