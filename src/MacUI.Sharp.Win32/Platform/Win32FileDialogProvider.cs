using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows (Win32) file and folder picker dialog provider backed by
/// <c>comdlg32.dll</c> (<c>GetOpenFileNameW</c>, <c>GetSaveFileNameW</c>) and
/// <c>shell32.dll</c> (<c>SHBrowseForFolderW</c>, <c>SHGetPathFromIDListW</c>).
/// </summary>
public sealed class Win32FileDialogProvider : IMacFileDialogProvider
{
    private const int OpenFileBufferChars = 65536;
    private const int SaveFileBufferChars = 32768;
    private const int FolderPathBufferChars = 1024;
    private const int RpcEChangedMode = unchecked((int)0x80010106);

    /// <summary>
    /// Converts a sequence of <see cref="MacFileDialogFilter"/> entries into a Win32 double-null-terminated
    /// <c>OPENFILENAMEW.lpstrFilter</c> string (e.g. <c>"Images (*.png;*.jpg)\0*.png;*.jpg\0\0"</c>).
    /// Falls back to <c>"All Files (*.*)\0*.*\0\0"</c> when no filters are supplied.
    /// </summary>
    public static string BuildFilterString(IReadOnlyList<MacFileDialogFilter>? filters)
    {
        if (filters == null || filters.Count == 0)
            return "All Files (*.*)\0*.*\0\0";

        var builder = new StringBuilder();
        var seenPatterns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < filters.Count; i++)
        {
            MacFileDialogFilter? filter = filters[i];
            if (filter == null)
                continue;

            seenPatterns.Clear();
            var normalizedPatterns = new List<string>();

            if (filter.Extensions != null)
            {
                for (int j = 0; j < filter.Extensions.Count; j++)
                {
                    string? normalized = NormalizeExtensionPattern(filter.Extensions[j]);
                    if (normalized != null && seenPatterns.Add(normalized))
                        normalizedPatterns.Add(normalized);
                }
            }

            if (normalizedPatterns.Count == 0)
                normalizedPatterns.Add("*.*");

            string patternSpec = string.Join(";", normalizedPatterns);
            string baseName = string.IsNullOrWhiteSpace(filter.Name) ? "Files" : filter.Name.Trim();
            string displayLabel = baseName.IndexOf('(') >= 0 && baseName.IndexOf(')') >= 0
                ? baseName
                : $"{baseName} ({patternSpec})";

            builder.Append(displayLabel);
            builder.Append('\0');
            builder.Append(patternSpec);
            builder.Append('\0');
        }

        if (builder.Length == 0)
            return "All Files (*.*)\0*.*\0\0";

        builder.Append('\0');
        return builder.ToString();
    }

    /// <summary>
    /// Parses the null-separated output buffer returned by Win32 <c>GetOpenFileNameW</c>, supporting
    /// both single-file format (<c>"C:\Dir\file.txt\0\0"</c>) and explorer multi-select format
    /// (<c>"C:\Dir\0file1.txt\0file2.txt\0\0"</c>).
    /// </summary>
    public static IReadOnlyList<string> ParseOpenFileBuffer(string? rawBuffer)
    {
        if (string.IsNullOrEmpty(rawBuffer) || rawBuffer![0] == '\0')
            return Array.Empty<string>();

        var segments = new List<string>();
        int start = 0;
        int length = rawBuffer.Length;

        while (start < length)
        {
            int nullIndex = rawBuffer.IndexOf('\0', start);
            if (nullIndex < 0)
            {
                string tail = rawBuffer.Substring(start);
                if (tail.Length > 0)
                    segments.Add(tail);
                break;
            }

            if (nullIndex == start)
            {
                // Reached double-null terminator; ignore any trailing buffer contents.
                break;
            }

            segments.Add(rawBuffer.Substring(start, nullIndex - start));
            start = nullIndex + 1;
        }

        if (segments.Count == 0)
            return Array.Empty<string>();

        if (segments.Count == 1)
            return new[] { segments[0] };

        string directory = segments[0];
        var resolved = new string[segments.Count - 1];
        for (int i = 1; i < segments.Count; i++)
            resolved[i - 1] = CombineDialogPath(directory, segments[i]);

        return resolved;
    }

    /// <inheritdoc />
    public MacFileDialogResult ShowOpenFileDialog(MacOpenFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (!PlatformInfo.IsWindows)
            return MacFileDialogResult.Cancelled;

        string filterString = BuildFilterString(options.Filters);
        IntPtr fileBufferPtr = IntPtr.Zero;
        IntPtr filterPtr = IntPtr.Zero;
        IntPtr initialDirPtr = IntPtr.Zero;
        IntPtr titlePtr = IntPtr.Zero;

        try
        {
            fileBufferPtr = AllocateZeroedUnicodeBuffer(OpenFileBufferChars);
            filterPtr = AllocateRawUnicodeString(filterString);
            if (!string.IsNullOrWhiteSpace(options.InitialDirectory))
                initialDirPtr = Marshal.StringToHGlobalUni(options.InitialDirectory);
            if (!string.IsNullOrWhiteSpace(options.Title))
                titlePtr = Marshal.StringToHGlobalUni(options.Title);

            uint flags = Win32Native.OFN_EXPLORER |
                         Win32Native.OFN_FILEMUSTEXIST |
                         Win32Native.OFN_PATHMUSTEXIST |
                         Win32Native.OFN_NOCHANGEDIR |
                         Win32Native.OFN_HIDEREADONLY;

            if (options.AllowMultiple)
                flags |= Win32Native.OFN_ALLOWMULTISELECT;

            var ofn = new Win32Native.OPENFILENAMEW
            {
                lStructSize = (uint)Marshal.SizeOf(typeof(Win32Native.OPENFILENAMEW)),
                hwndOwner = ResolveValidOwner(options.OwnerHandle),
                lpstrFilter = filterPtr,
                nFilterIndex = 1,
                lpstrFile = fileBufferPtr,
                nMaxFile = OpenFileBufferChars,
                lpstrInitialDir = initialDirPtr,
                lpstrTitle = titlePtr,
                Flags = flags
            };

            if (!Win32Native.GetOpenFileNameW(ref ofn))
                return MacFileDialogResult.Cancelled;

            string rawBuffer = ReadDoubleNullTerminatedBuffer(fileBufferPtr, OpenFileBufferChars);
            IReadOnlyList<string> paths = ParseOpenFileBuffer(rawBuffer);
            return paths.Count > 0
                ? new MacFileDialogResult(true, paths)
                : MacFileDialogResult.Cancelled;
        }
        catch
        {
            return MacFileDialogResult.Cancelled;
        }
        finally
        {
            FreeHGlobalIfSet(fileBufferPtr);
            FreeHGlobalIfSet(filterPtr);
            FreeHGlobalIfSet(initialDirPtr);
            FreeHGlobalIfSet(titlePtr);
        }
    }

    /// <inheritdoc />
    public MacFileDialogResult ShowSaveFileDialog(MacSaveFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (!PlatformInfo.IsWindows)
            return MacFileDialogResult.Cancelled;

        string filterString = BuildFilterString(options.Filters);
        IntPtr fileBufferPtr = IntPtr.Zero;
        IntPtr filterPtr = IntPtr.Zero;
        IntPtr initialDirPtr = IntPtr.Zero;
        IntPtr titlePtr = IntPtr.Zero;
        IntPtr defExtPtr = IntPtr.Zero;

        try
        {
            fileBufferPtr = AllocateZeroedUnicodeBuffer(SaveFileBufferChars);

            if (!string.IsNullOrWhiteSpace(options.SuggestedFileName))
            {
                string suggested = options.SuggestedFileName!.Trim();
                int copyLen = Math.Min(suggested.Length, SaveFileBufferChars - 1);
                if (copyLen > 0)
                {
                    char[] initialChars = new char[copyLen + 1];
                    suggested.CopyTo(0, initialChars, 0, copyLen);
                    initialChars[copyLen] = '\0';
                    Marshal.Copy(initialChars, 0, fileBufferPtr, initialChars.Length);
                }
            }

            filterPtr = AllocateRawUnicodeString(filterString);
            if (!string.IsNullOrWhiteSpace(options.InitialDirectory))
                initialDirPtr = Marshal.StringToHGlobalUni(options.InitialDirectory);
            if (!string.IsNullOrWhiteSpace(options.Title))
                titlePtr = Marshal.StringToHGlobalUni(options.Title);

            string? defaultExt = NormalizeDefaultExtension(options.DefaultExtension);
            if (!string.IsNullOrEmpty(defaultExt))
                defExtPtr = Marshal.StringToHGlobalUni(defaultExt);

            uint flags = Win32Native.OFN_EXPLORER |
                         Win32Native.OFN_OVERWRITEPROMPT |
                         Win32Native.OFN_PATHMUSTEXIST |
                         Win32Native.OFN_NOCHANGEDIR |
                         Win32Native.OFN_HIDEREADONLY;

            var ofn = new Win32Native.OPENFILENAMEW
            {
                lStructSize = (uint)Marshal.SizeOf(typeof(Win32Native.OPENFILENAMEW)),
                hwndOwner = ResolveValidOwner(options.OwnerHandle),
                lpstrFilter = filterPtr,
                nFilterIndex = 1,
                lpstrFile = fileBufferPtr,
                nMaxFile = SaveFileBufferChars,
                lpstrInitialDir = initialDirPtr,
                lpstrTitle = titlePtr,
                lpstrDefExt = defExtPtr,
                Flags = flags
            };

            if (!Win32Native.GetSaveFileNameW(ref ofn))
                return MacFileDialogResult.Cancelled;

            string? selectedPath = Marshal.PtrToStringUni(fileBufferPtr);
            return !string.IsNullOrWhiteSpace(selectedPath)
                ? new MacFileDialogResult(true, new[] { selectedPath! })
                : MacFileDialogResult.Cancelled;
        }
        catch
        {
            return MacFileDialogResult.Cancelled;
        }
        finally
        {
            FreeHGlobalIfSet(fileBufferPtr);
            FreeHGlobalIfSet(filterPtr);
            FreeHGlobalIfSet(initialDirPtr);
            FreeHGlobalIfSet(titlePtr);
            FreeHGlobalIfSet(defExtPtr);
        }
    }

    /// <inheritdoc />
    public MacFileDialogResult ShowFolderPickerDialog(MacFolderPickerOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (!PlatformInfo.IsWindows)
            return MacFileDialogResult.Cancelled;

        IntPtr displayNamePtr = IntPtr.Zero;
        IntPtr titlePtr = IntPtr.Zero;
        IntPtr initialDirPtr = IntPtr.Zero;
        IntPtr pidl = IntPtr.Zero;
        bool shouldUninitializeCom = false;

        try
        {
            int comHr = Win32Native.CoInitializeEx(IntPtr.Zero, Win32Native.COINIT_APARTMENTTHREADED);
            shouldUninitializeCom = comHr == 0 || comHr == 1;
            bool isStaCompatible = comHr != RpcEChangedMode;

            displayNamePtr = AllocateZeroedUnicodeBuffer(FolderPathBufferChars);
            if (!string.IsNullOrWhiteSpace(options.Title))
                titlePtr = Marshal.StringToHGlobalUni(options.Title);

            Win32Native.BrowseCallbackProc? callback = null;
            if (!string.IsNullOrWhiteSpace(options.InitialDirectory))
            {
                initialDirPtr = Marshal.StringToHGlobalUni(options.InitialDirectory);
                callback = BrowseInitialDirectoryCallback;
            }

            uint flags = Win32Native.BIF_RETURNONLYFSDIRS;
            if (isStaCompatible)
                flags |= Win32Native.BIF_NEWDIALOGSTYLE | Win32Native.BIF_USENEWUI;

            var bi = new Win32Native.BROWSEINFOW
            {
                hwndOwner = ResolveValidOwner(options.OwnerHandle),
                pidlRoot = IntPtr.Zero,
                pszDisplayName = displayNamePtr,
                lpszTitle = titlePtr,
                ulFlags = flags,
                lpfn = callback != null ? Marshal.GetFunctionPointerForDelegate(callback) : IntPtr.Zero,
                lParam = initialDirPtr
            };

            pidl = Win32Native.SHBrowseForFolderW(ref bi);
            GC.KeepAlive(callback);

            if (pidl == IntPtr.Zero)
                return MacFileDialogResult.Cancelled;

            char[] pathBuffer = new char[FolderPathBufferChars];
            if (!Win32Native.SHGetPathFromIDListW(pidl, pathBuffer))
                return MacFileDialogResult.Cancelled;

            int nullTerm = Array.IndexOf(pathBuffer, '\0');
            string resolvedPath = nullTerm >= 0
                ? new string(pathBuffer, 0, nullTerm)
                : new string(pathBuffer);

            return !string.IsNullOrWhiteSpace(resolvedPath)
                ? new MacFileDialogResult(true, new[] { resolvedPath })
                : MacFileDialogResult.Cancelled;
        }
        catch
        {
            return MacFileDialogResult.Cancelled;
        }
        finally
        {
            if (pidl != IntPtr.Zero)
                Win32Native.CoTaskMemFree(pidl);

            FreeHGlobalIfSet(displayNamePtr);
            FreeHGlobalIfSet(titlePtr);
            FreeHGlobalIfSet(initialDirPtr);

            if (shouldUninitializeCom)
                Win32Native.CoUninitialize();
        }
    }

    private static int BrowseInitialDirectoryCallback(IntPtr hwnd, uint uMsg, IntPtr lParam, IntPtr lpData)
    {
        if (uMsg == Win32Native.BFFM_INITIALIZED && lpData != IntPtr.Zero)
        {
            Win32Native.SendMessageW(hwnd, Win32Native.BFFM_SETSELECTIONW, new IntPtr(1), lpData);
        }

        return 0;
    }

    private static string? NormalizeExtensionPattern(string? extension)
    {
        if (string.IsNullOrWhiteSpace(extension))
            return null;

        string trimmed = extension!.Trim();
        if (trimmed == "*" || trimmed == "*.*" || trimmed == ".*")
            return "*.*";

        if (trimmed.StartsWith("*.", StringComparison.Ordinal))
            return trimmed.Length > 2 ? trimmed : "*.*";

        if (trimmed[0] == '.')
            return trimmed.Length > 1 ? "*" + trimmed : "*.*";

        return "*." + trimmed;
    }

    private static string? NormalizeDefaultExtension(string? defaultExtension)
    {
        if (string.IsNullOrWhiteSpace(defaultExtension))
            return null;

        string trimmed = defaultExtension!.Trim();
        while (trimmed.Length > 0 && (trimmed[0] == '.' || trimmed[0] == '*'))
            trimmed = trimmed.Substring(1);

        return trimmed.Length > 0 ? trimmed : null;
    }

    private static string CombineDialogPath(string directory, string fileName)
    {
        if (string.IsNullOrEmpty(directory))
            return fileName;

        char lastChar = directory[directory.Length - 1];
        if (lastChar == '\\' || lastChar == '/')
            return directory + fileName;

        char separator = directory.IndexOf('\\') >= 0
            ? '\\'
            : directory.IndexOf('/') >= 0
                ? '/'
                : Path.DirectorySeparatorChar;

        return directory + separator + fileName;
    }

    private static IntPtr ResolveValidOwner(IntPtr ownerHandle)
    {
        if (ownerHandle == IntPtr.Zero)
            return IntPtr.Zero;

        try
        {
            return Win32Native.IsWindow(ownerHandle) ? ownerHandle : IntPtr.Zero;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    private static unsafe IntPtr AllocateZeroedUnicodeBuffer(int charCount)
    {
        int byteCount = checked(charCount * sizeof(char));
        IntPtr ptr = Marshal.AllocHGlobal(byteCount);
        byte* bytes = (byte*)ptr.ToPointer();
        for (int i = 0; i < byteCount; i++)
            bytes[i] = 0;
        return ptr;
    }

    private static IntPtr AllocateRawUnicodeString(string value)
    {
        char[] chars = value.ToCharArray();
        IntPtr ptr = Marshal.AllocHGlobal(checked(chars.Length * sizeof(char)));
        Marshal.Copy(chars, 0, ptr, chars.Length);
        return ptr;
    }

    private static unsafe string ReadDoubleNullTerminatedBuffer(IntPtr bufferPtr, int maxChars)
    {
        if (bufferPtr == IntPtr.Zero || maxChars <= 0)
            return string.Empty;

        char* chars = (char*)bufferPtr.ToPointer();
        if (chars[0] == '\0')
            return string.Empty;

        int length = 0;
        while (length < maxChars)
        {
            if (chars[length] == '\0')
            {
                if (length + 1 >= maxChars || chars[length + 1] == '\0')
                {
                    // Include double-null terminator in returned slice for exact format parity.
                    length = Math.Min(maxChars, length + 2);
                    break;
                }
            }

            length++;
        }

        return length > 0 ? new string(chars, 0, length) : string.Empty;
    }

    private static void FreeHGlobalIfSet(IntPtr ptr)
    {
        if (ptr != IntPtr.Zero)
            Marshal.FreeHGlobal(ptr);
    }
}
