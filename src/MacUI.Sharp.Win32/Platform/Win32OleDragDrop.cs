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

namespace MacUI.Sharp.Win32;

/// <summary>
/// NativeAOT-safe (zero <c>[ComImport]</c>) Win32 OLE bidirectional drag-and-drop engine using
/// manual COM vtables for inbound <c>IDropTarget</c> (<c>RegisterDragDrop</c>) and outbound
/// <c>IDropSource</c> + <c>IDataObject</c> + <c>IEnumFORMATETC</c> (<c>DoDragDrop</c>).
/// </summary>
internal static class Win32OleDragDrop
{
    internal static readonly Guid IidUnknown = new("00000000-0000-0000-C000-000000000046");
    internal static readonly Guid IidDataObject = new("0000010E-0000-0000-C000-000000000046");
    internal static readonly Guid IidEnumFormatEtc = new("00000103-0000-0000-C000-000000000046");
    internal static readonly Guid IidDropSource = new("00000121-0000-0000-C000-000000000046");
    internal static readonly Guid IidDropTarget = new("00000122-0000-0000-C000-000000000046");

    internal const int DataSSameFormatEtc = 0x00040130;
    private const uint MaxDroppedFileCount = 4096;
    private const uint MaxPreviewFileCount = 64;
    private const int MaxPreviewTextChars = 1024;

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DataObjectGetDataDelegate(
        IntPtr self,
        ref Win32Native.FORMATETC pformatetcIn,
        out Win32Native.STGMEDIUM pmedium);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int DataObjectQueryGetDataDelegate(
        IntPtr self,
        ref Win32Native.FORMATETC pformatetc);
#endif

    private static uint s_cfHtmlFormat;

    internal static ushort GetHtmlClipboardFormat()
    {
        uint cached = Volatile.Read(ref s_cfHtmlFormat);
        if (cached != 0)
            return unchecked((ushort)cached);

        if (!PlatformInfo.IsWindows)
            return 0;

        try
        {
            uint registered = Win32Native.RegisterClipboardFormatW("HTML Format");
            if (registered != 0)
                Volatile.Write(ref s_cfHtmlFormat, registered);
            return unchecked((ushort)registered);
        }
        catch
        {
            return 0;
        }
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
    /// and expensive <c>CF_HTML</c> materialization until <c>Drop</c>).
    /// </summary>
    internal static MacDataObject ExtractPreviewDataObject(IntPtr pDataObj)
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
        }
        catch
        {
            // Ignore malformed external IDataObject implementations gracefully.
        }

        return data;
    }

    internal static MacDataObject ExtractDataObject(IntPtr pDataObj)
    {
        var data = new MacDataObject();
        if (pDataObj == IntPtr.Zero || !PlatformInfo.IsWindows)
            return data;

        try
        {
            // 1. CF_HDROP file list
            if ((TryQueryHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_HDROP), out bool hDropNotImpl) || hDropNotImpl) &&
                TryGetHGlobal(pDataObj, unchecked((ushort)Win32Native.CF_HDROP), out Win32Native.STGMEDIUM dropMedium))
            {
                try
                {
                    IReadOnlyList<string>? files = ReadHDropFiles(dropMedium.unionmember, MaxDroppedFileCount);
                    if (files != null && files.Count > 0)
                        data.Files = files;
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
                    string? text = ReadUnicodeTextFromHGlobal(textMedium.unionmember);
                    if (text != null)
                        data.Text = text;
                }
                finally
                {
                    Win32Native.ReleaseStgMedium(ref textMedium);
                }
            }

            // 3. "HTML Format" (CF_HTML)
            ushort cfHtml = GetHtmlClipboardFormat();
            if (cfHtml != 0 &&
                (TryQueryHGlobal(pDataObj, cfHtml, out bool htmlNotImpl) || htmlNotImpl) &&
                TryGetHGlobal(pDataObj, cfHtml, out Win32Native.STGMEDIUM htmlMedium))
            {
                try
                {
                    string? html = ReadCfHtmlFromHGlobal(htmlMedium.unionmember);
                    if (!string.IsNullOrEmpty(html))
                        data.Html = html;
                }
                finally
                {
                    Win32Native.ReleaseStgMedium(ref htmlMedium);
                }
            }
        }
        catch
        {
            // Ignore malformed external IDataObject implementations gracefully.
        }

        return data;
    }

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
        out Win32Native.STGMEDIUM medium)
    {
        medium = default;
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

    private static string? ReadCfHtmlFromHGlobal(IntPtr hGlobal)
    {
        if (hGlobal == IntPtr.Zero)
            return null;

        IntPtr lockedPtr = Win32Native.GlobalLock(hGlobal);
        if (lockedPtr == IntPtr.Zero)
            return null;

        try
        {
            ulong sizeBytes = Win32Native.GlobalSize(hGlobal).ToUInt64();
            if (sizeBytes == 0)
                return null;

            int safeLen = (int)Math.Min(sizeBytes, 16UL * 1024UL * 1024UL);
            byte[] bytes = new byte[safeLen];
            Marshal.Copy(lockedPtr, bytes, 0, safeLen);

            int nullIndex = Array.IndexOf(bytes, (byte)0);
            int actualLen = nullIndex >= 0 ? nullIndex : bytes.Length;
            if (actualLen <= 0)
                return null;

            return ExtractCfHtmlFragment(bytes, actualLen);
        }
        finally
        {
            Win32Native.GlobalUnlock(hGlobal);
        }
    }

    private const int MaxCfHtmlHeaderScanBytes = 1024;

    internal static string ExtractCfHtmlFragment(byte[] utf8Bytes, int length)
    {
        if (utf8Bytes == null || utf8Bytes.Length == 0 || length <= 0)
            return string.Empty;

        int safeLength = Math.Min(utf8Bytes.Length, length);
        int headerScanLimit = Math.Min(safeLength, MaxCfHtmlHeaderScanBytes);
        int firstTagIndex = Array.IndexOf(utf8Bytes, (byte)'<', 0, headerScanLimit);
        int headerByteLen = firstTagIndex >= 0 ? firstTagIndex : headerScanLimit;

        if (headerByteLen > 0)
        {
            string headerRegion = Encoding.UTF8.GetString(utf8Bytes, 0, headerByteLen);
            if (TryParseCfHtmlOffset(headerRegion, "StartFragment:", out int startFrag) &&
                TryParseCfHtmlOffset(headerRegion, "EndFragment:", out int endFrag) &&
                startFrag >= 0 &&
                endFrag >= startFrag &&
                endFrag <= safeLength)
            {
                return endFrag == startFrag
                    ? string.Empty
                    : Encoding.UTF8.GetString(utf8Bytes, startFrag, endFrag - startFrag);
            }
        }

        string full = Encoding.UTF8.GetString(utf8Bytes, 0, safeLength);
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

        return full;
    }

    private static bool TryParseCfHtmlOffset(string headerRegion, string key, out int offset)
    {
        offset = -1;
        if (string.IsNullOrEmpty(headerRegion))
            return false;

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

            // Stop immediately upon encountering HTML markup.
            if (headerRegion[segStart] == '<')
                break;

            if (segLen >= key.Length &&
                string.Compare(headerRegion, segStart, key, 0, key.Length, StringComparison.OrdinalIgnoreCase) == 0)
            {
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
        }

        return false;
    }

    internal static byte[] BuildCfHtmlPayload(string htmlFragment)
    {
        const string headerTemplate =
            "Version:0.9\r\n" +
            "StartHTML:{0:D10}\r\n" +
            "EndHTML:{1:D10}\r\n" +
            "StartFragment:{2:D10}\r\n" +
            "EndFragment:{3:D10}\r\n";
        const string prefix = "<html><body>\r\n<!--StartFragment-->";
        const string suffix = "<!--EndFragment-->\r\n</body></html>";

        int headerByteLen = Encoding.UTF8.GetByteCount(
            string.Format(CultureInfo.InvariantCulture, headerTemplate, 0, 0, 0, 0));
        int prefixByteLen = Encoding.UTF8.GetByteCount(prefix);
        int fragmentByteLen = Encoding.UTF8.GetByteCount(htmlFragment);
        int suffixByteLen = Encoding.UTF8.GetByteCount(suffix);

        int startHtml = headerByteLen;
        int startFragment = startHtml + prefixByteLen;
        int endFragment = startFragment + fragmentByteLen;
        int endHtml = endFragment + suffixByteLen;

        string payload = string.Format(
            CultureInfo.InvariantCulture,
            headerTemplate,
            startHtml,
            endHtml,
            startFragment,
            endFragment) + prefix + htmlFragment + suffix;

        byte[] utf8 = Encoding.UTF8.GetBytes(payload);
        byte[] terminated = new byte[utf8.Length + 1];
        Buffer.BlockCopy(utf8, 0, terminated, 0, utf8.Length);
        terminated[utf8.Length] = 0;
        return terminated;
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
#else
    private static int InvokeDataObjectQueryGetData(IntPtr pDataObj, Win32Native.FORMATETC format) =>
        GetComVtableDelegate<DataObjectQueryGetDataDelegate>(pDataObj, 5)(pDataObj, ref format);

    private static int InvokeDataObjectGetData(
        IntPtr pDataObj,
        Win32Native.FORMATETC format,
        out Win32Native.STGMEDIUM medium) =>
        GetComVtableDelegate<DataObjectGetDataDelegate>(pDataObj, 3)(pDataObj, ref format, out medium);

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
/// <c>"HTML Format"</c>).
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
    private readonly Action<MacDragEventArgs> _onDragEnter;
    private readonly Action<MacDragEventArgs> _onDragOver;
    private readonly Action _onDragLeave;
    private readonly Action<MacDragEventArgs> _onDrop;

    private MacDataObject? _currentData;
    private bool _registered;
    private bool _oleInitializedByTarget;
    private volatile bool _detached;

    private Win32OleDropTarget(
        IntPtr hwnd,
        Func<float> dpiScaleProvider,
        Action<MacDragEventArgs> onDragEnter,
        Action<MacDragEventArgs> onDragOver,
        Action onDragLeave,
        Action<MacDragEventArgs> onDrop)
        : base(Win32OleDragDrop.IidDropTarget)
    {
        _hwnd = hwnd;
        _ownerThreadId = Environment.CurrentManagedThreadId;
        _dpiScaleProvider = dpiScaleProvider;
        _onDragEnter = onDragEnter;
        _onDragOver = onDragOver;
        _onDragLeave = onDragLeave;
        _onDrop = onDrop;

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
        out Win32OleDropTarget? dropTarget)
    {
        dropTarget = null;
        if (!PlatformInfo.IsWindows || hwnd == IntPtr.Zero)
            return false;

        Win32OleDropTarget? candidate = null;
        try
        {
            candidate = new Win32OleDropTarget(hwnd, dpiScaleProvider, onDragEnter, onDragOver, onDragLeave, onDrop);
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
            MacDataObject data = Win32OleDragDrop.ExtractPreviewDataObject(pDataObj);
            _currentData = data;

            var args = new MacDragEventArgs(
                ScreenToClientDip(pt),
                data,
                allowed,
                Win32OleDragDrop.ExtractKeyModifiers(grfKeyState),
                sourceElement: null,
                isExternalOsDrag: true);

            _onDragEnter(args);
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

            _onDragOver(args);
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
                _onDragLeave();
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

            MacDataObject extracted = Win32OleDragDrop.ExtractDataObject(pDataObj);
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
                ScreenToClientDip(pt),
                data,
                allowed,
                Win32OleDragDrop.ExtractKeyModifiers(grfKeyState),
                sourceElement: null,
                isExternalOsDrag: true);

            _onDrop(args);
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
/// and <c>"HTML Format"</c> for outbound <c>ole32.dll!DoDragDrop</c> sessions.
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
    private readonly IReadOnlyList<string>? _files;
    private readonly ushort _cfHtml;
    private readonly Win32Native.FORMATETC[] _formats;

    internal Win32OleDataObject(MacDataObject data)
        : base(Win32OleDragDrop.IidDataObject)
    {
        _text = data.Text;
        _html = data.Html;
        _files = data.Files is { Count: > 0 } ? new List<string>(data.Files) : null;
        _cfHtml = _html != null ? Win32OleDragDrop.GetHtmlClipboardFormat() : (ushort)0;

        var formatList = new List<Win32Native.FORMATETC>(3);
        if (_files != null && _files.Count > 0)
            formatList.Add(CreateHGlobalFormatEtc(unchecked((ushort)Win32Native.CF_HDROP)));
        if (_text != null)
            formatList.Add(CreateHGlobalFormatEtc(unchecked((ushort)Win32Native.CF_UNICODETEXT)));
        if (_html != null && _cfHtml != 0)
            formatList.Add(CreateHGlobalFormatEtc(_cfHtml));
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
                (_cfHtml != 0 && formatIn.cfFormat == _cfHtml && _html != null))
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
