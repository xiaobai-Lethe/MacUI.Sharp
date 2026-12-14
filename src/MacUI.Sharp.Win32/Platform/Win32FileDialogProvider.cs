using System.IO;
#if NET8_0_OR_GREATER
using System.Runtime.CompilerServices;
#endif
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Native Windows (Win32) file and folder picker dialog provider backed by
/// Vista+ COM <c>IFileOpenDialog</c> (open file &amp; <c>FOS_PICKFOLDERS</c> folder picker) and
/// <c>IFileSaveDialog</c> (save file) with NativeAOT-safe manual COM vtable dispatch and automatic
/// STA apartment marshaling, falling back cleanly to legacy <c>comdlg32.dll</c>
/// (<c>GetOpenFileNameW</c>, <c>GetSaveFileNameW</c>) and <c>shell32.dll</c>
/// (<c>SHBrowseForFolderW</c>) only if COM activation fails.
/// </summary>
public sealed partial class Win32FileDialogProvider : IMacFileDialogProvider
{
    private const int OpenFileBufferChars = 65536;
    private const int SaveFileBufferChars = 32768;
    private const int FolderPathBufferChars = 1024;
    private const int RpcEChangedMode = unchecked((int)0x80010106);
    private const int HresultErrorCancelled = unchecked((int)0x800704C7);

    private const uint FosOverwritePrompt = 0x00000002;
    private const uint FosNoChangeDir = 0x00000008;
    private const uint FosPickFolders = 0x00000020;
    private const uint FosForceFileSystem = 0x00000040;
    private const uint FosAllowMultiSelect = 0x00000200;
    private const uint FosPathMustExist = 0x00000800;
    private const uint FosFileMustExist = 0x00001000;
    private const uint FosNoReadOnlyReturn = 0x00008000;
    private const uint SigdnFileSysPath = 0x80058000;
    private const uint MwmoInputAvailable = 0x0004;
    private const uint WaitFailed = 0xFFFFFFFF;
    private const uint FallbackPumpTimeoutMs = 15;

    private static readonly Guid ClsidFileOpenDialog = new("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7");
    private static readonly Guid IidFileOpenDialog = new("d57c7288-d4ad-4768-be02-9d969532d960");
    private static readonly Guid ClsidFileSaveDialog = new("C0B4E2F3-BA21-4773-8DBA-335EC946EB8B");
    private static readonly Guid IidFileSaveDialog = new("84bccd23-5fde-4cdb-aea4-af64b83d78ab");
    private static readonly Guid IidShellItem = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");
    private static readonly (string DisplayName, string Spec)[] DefaultComFilterSpecs =
    {
        ("All Files (*.*)", "*.*")
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct ComDlgFilterSpec
    {
        public IntPtr pszName;
        public IntPtr pszSpec;
    }

#if !NET8_0_OR_GREATER
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ComReleaseDelegate(IntPtr self);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ModalWindowShowDelegate(IntPtr self, IntPtr hwndOwner);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int FileDialogSetFileTypesDelegate(IntPtr self, uint cFileTypes, IntPtr rgFilterSpec);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int FileDialogSetFileTypeIndexDelegate(IntPtr self, uint iFileType);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int FileDialogSetOptionsDelegate(IntPtr self, uint fos);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int FileDialogGetOptionsDelegate(IntPtr self, out uint pfos);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int FileDialogSetFolderDelegate(IntPtr self, IntPtr psi);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int FileDialogSetFileNameDelegate(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string pszName);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int FileDialogSetTitleDelegate(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string pszTitle);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int FileDialogGetResultDelegate(IntPtr self, out IntPtr ppsi);

    [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    private delegate int FileDialogSetDefaultExtensionDelegate(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string pszDefaultExtension);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int FileOpenDialogGetResultsDelegate(IntPtr self, out IntPtr ppenum);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ShellItemGetDisplayNameDelegate(IntPtr self, uint sigdnName, out IntPtr ppszName);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ShellItemArrayGetCountDelegate(IntPtr self, out uint pdwNumItems);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ShellItemArrayGetItemAtDelegate(IntPtr self, uint dwIndex, out IntPtr ppsi);
#endif

#if NET8_0_OR_GREATER
    [LibraryImport(Win32Native.Shell32, StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHCreateItemFromParsingName(
        string pszPath,
        IntPtr pbc,
        ref Guid riid,
        out IntPtr ppv);

    [LibraryImport(Win32Native.Kernel32)]
    private static partial uint GetCurrentThreadId();

    [LibraryImport(Win32Native.User32)]
    private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [LibraryImport(Win32Native.User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowEnabled(IntPtr hWnd);

    [LibraryImport(Win32Native.User32, SetLastError = true)]
    private static partial uint MsgWaitForMultipleObjectsEx(
        uint nCount,
        ref IntPtr pHandles,
        uint dwMilliseconds,
        uint dwWakeMask,
        uint dwFlags);

    [LibraryImport(Win32Native.User32, EntryPoint = "MsgWaitForMultipleObjectsEx", SetLastError = true)]
    private static partial uint MsgWaitForMultipleObjectsExNoHandles(
        uint nCount,
        IntPtr pHandles,
        uint dwMilliseconds,
        uint dwWakeMask,
        uint dwFlags);
#else
    [DllImport(Win32Native.Shell32, CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SHCreateItemFromParsingName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszPath,
        IntPtr pbc,
        ref Guid riid,
        out IntPtr ppv);

    [DllImport(Win32Native.Kernel32)]
    private static extern uint GetCurrentThreadId();

    [DllImport(Win32Native.User32)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport(Win32Native.User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowEnabled(IntPtr hWnd);

    [DllImport(Win32Native.User32, SetLastError = true)]
    private static extern uint MsgWaitForMultipleObjectsEx(
        uint nCount,
        ref IntPtr pHandles,
        uint dwMilliseconds,
        uint dwWakeMask,
        uint dwFlags);

    [DllImport(Win32Native.User32, EntryPoint = "MsgWaitForMultipleObjectsEx", SetLastError = true)]
    private static extern uint MsgWaitForMultipleObjectsExNoHandles(
        uint nCount,
        IntPtr pHandles,
        uint dwMilliseconds,
        uint dwWakeMask,
        uint dwFlags);
#endif

    /// <summary>
    /// Converts a sequence of <see cref="MacFileDialogFilter"/> entries into Vista+ COM
    /// <c>COMDLG_FILTERSPEC</c> display-name and semicolon-delimited pattern pairs
    /// (e.g. <c>("Images (*.png;*.jpg)", "*.png;*.jpg")</c>).
    /// Falls back to <c>[("All Files (*.*)", "*.*")]</c> when no filters are supplied.
    /// </summary>
    public static IReadOnlyList<(string DisplayName, string Spec)> BuildComFilterSpecs(
        IReadOnlyList<MacFileDialogFilter>? filters)
    {
        if (filters == null || filters.Count == 0)
            return DefaultComFilterSpecs;

        var specs = new List<(string DisplayName, string Spec)>(filters.Count);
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

            specs.Add((displayLabel, patternSpec));
        }

        if (specs.Count == 0)
            return DefaultComFilterSpecs;

        return specs;
    }

    /// <summary>
    /// Converts a sequence of <see cref="MacFileDialogFilter"/> entries into a Win32 double-null-terminated
    /// <c>OPENFILENAMEW.lpstrFilter</c> string (e.g. <c>"Images (*.png;*.jpg)\0*.png;*.jpg\0\0"</c>).
    /// Falls back to <c>"All Files (*.*)\0*.*\0\0"</c> when no filters are supplied.
    /// </summary>
    public static string BuildFilterString(IReadOnlyList<MacFileDialogFilter>? filters)
    {
        IReadOnlyList<(string DisplayName, string Spec)> specs = BuildComFilterSpecs(filters);
        var builder = new StringBuilder();
        for (int i = 0; i < specs.Count; i++)
        {
            builder.Append(specs[i].DisplayName);
            builder.Append('\0');
            builder.Append(specs[i].Spec);
            builder.Append('\0');
        }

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

        return ExecuteOnStaThread(
            options.OwnerHandle,
            "MacUI.Sharp.Win32.OpenFileDialogSTA",
            isStaCompatible => isStaCompatible && TryShowVistaOpenFileDialog(options, out MacFileDialogResult vistaResult)
                ? vistaResult
                : ShowLegacyOpenFileDialog(options),
            () => ShowLegacyOpenFileDialog(options));
    }

    /// <inheritdoc />
    public MacFileDialogResult ShowSaveFileDialog(MacSaveFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (!PlatformInfo.IsWindows)
            return MacFileDialogResult.Cancelled;

        return ExecuteOnStaThread(
            options.OwnerHandle,
            "MacUI.Sharp.Win32.SaveFileDialogSTA",
            isStaCompatible => isStaCompatible && TryShowVistaSaveFileDialog(options, out MacFileDialogResult vistaResult)
                ? vistaResult
                : ShowLegacySaveFileDialog(options),
            () => ShowLegacySaveFileDialog(options));
    }

    /// <inheritdoc />
    public MacFileDialogResult ShowFolderPickerDialog(MacFolderPickerOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        if (!PlatformInfo.IsWindows)
            return MacFileDialogResult.Cancelled;

        return ExecuteOnStaThread(
            options.OwnerHandle,
            "MacUI.Sharp.Win32.FolderDialogSTA",
            isStaCompatible => ShowFolderPickerOnInitializedStaThread(options, isStaCompatible),
            () => ShowLegacyBrowseFolderDialog(options, isStaCompatible: false));
    }

    private static MacFileDialogResult ExecuteOnStaThread(
        IntPtr ownerHandle,
        string staThreadName,
        Func<bool, MacFileDialogResult> onInitializedStaThread,
        Func<MacFileDialogResult> onCoInitializeFailure)
    {
        // Modern Vista+ IFileOpenDialog / IFileSaveDialog require an STA thread. On .NET 8+ apps
        // without [STAThread] (or calls from background/ThreadPool MTA threads), run on a dedicated
        // STA thread while pumping Win32 messages on the caller thread so cross-thread owner HWND
        // messages never deadlock.
        if (Thread.CurrentThread.IsThreadPoolThread ||
            Thread.CurrentThread.GetApartmentState() == ApartmentState.MTA)
        {
            return RunOnDedicatedStaThread(
                ownerHandle,
                staThreadName,
                () => RunWithComStaInit(onInitializedStaThread, onCoInitializeFailure));
        }

        int comHr;
        try
        {
            comHr = Win32Native.CoInitializeEx(IntPtr.Zero, Win32Native.COINIT_APARTMENTTHREADED);
        }
        catch
        {
            return onCoInitializeFailure();
        }

        if (comHr == RpcEChangedMode)
        {
            // Current thread is already initialized as COM MTA at the OS level; marshal to dedicated STA.
            return RunOnDedicatedStaThread(
                ownerHandle,
                staThreadName,
                () => RunWithComStaInit(onInitializedStaThread, onCoInitializeFailure));
        }

        bool shouldUninitializeCom = comHr == 0 || comHr == 1;
        try
        {
            return onInitializedStaThread(shouldUninitializeCom);
        }
        finally
        {
            if (shouldUninitializeCom)
            {
                try
                {
                    Win32Native.CoUninitialize();
                }
                catch
                {
                    // Ignore COM teardown errors.
                }
            }
        }
    }

    private static MacFileDialogResult RunWithComStaInit(
        Func<bool, MacFileDialogResult> onInitializedStaThread,
        Func<MacFileDialogResult> onCoInitializeFailure)
    {
        bool shouldUninitializeCom = false;
        try
        {
            int comHr = Win32Native.CoInitializeEx(IntPtr.Zero, Win32Native.COINIT_APARTMENTTHREADED);
            shouldUninitializeCom = comHr == 0 || comHr == 1;
            return onInitializedStaThread(shouldUninitializeCom);
        }
        catch
        {
            return onCoInitializeFailure();
        }
        finally
        {
            if (shouldUninitializeCom)
            {
                try
                {
                    Win32Native.CoUninitialize();
                }
                catch
                {
                    // Ignore COM teardown errors.
                }
            }
        }
    }

    private static MacFileDialogResult RunOnDedicatedStaThread(
        IntPtr ownerHandle,
        string staThreadName,
        Func<MacFileDialogResult> dialogFunc)
    {
        IntPtr validOwner = ResolveValidOwner(ownerHandle);
        bool ownerBelongsToCallerThread = false;
        bool wasOwnerEnabled = false;

        if (validOwner != IntPtr.Zero)
        {
            try
            {
                uint ownerThreadId = GetWindowThreadProcessId(validOwner, out _);
                ownerBelongsToCallerThread = ownerThreadId != 0u && ownerThreadId == GetCurrentThreadId();
                if (ownerBelongsToCallerThread)
                {
                    wasOwnerEnabled = IsWindowEnabled(validOwner);
                    if (wasOwnerEnabled)
                        Win32Native.EnableWindow(validOwner, false);
                }
            }
            catch
            {
                ownerBelongsToCallerThread = false;
                wasOwnerEnabled = false;
            }
        }

        IntPtr doneEvent = IntPtr.Zero;
        try
        {
            doneEvent = Win32Native.CreateEventW(IntPtr.Zero, bManualReset: true, bInitialState: false, lpName: null);
        }
        catch
        {
            doneEvent = IntPtr.Zero;
        }

        MacFileDialogResult result = MacFileDialogResult.Cancelled;
        bool sawQuitMessage = false;
        int quitExitCode = 0;

        using var doneSignal = new ManualResetEventSlim(false);
        try
        {
            var staThread = new Thread(() =>
            {
                try
                {
                    result = dialogFunc();
                }
                catch
                {
                    result = MacFileDialogResult.Cancelled;
                }
                finally
                {
                    try
                    {
                        doneSignal.Set();
                    }
                    catch
                    {
                        // Ignore managed completion signal errors during shutdown.
                    }

                    if (doneEvent != IntPtr.Zero)
                    {
                        try
                        {
                            Win32Native.SetEvent(doneEvent);
                        }
                        catch
                        {
                            // Ignore event signal failures during shutdown.
                        }
                    }
                }
            })
            {
                IsBackground = true,
                Name = staThreadName
            };

#if NET8_0_OR_GREATER
            if (OperatingSystem.IsWindows())
                staThread.SetApartmentState(ApartmentState.STA);
#else
            staThread.SetApartmentState(ApartmentState.STA);
#endif

            staThread.Start();

            bool completedViaKernelEvent = false;
            if (doneEvent != IntPtr.Zero)
            {
                // Pump Win32 messages via MsgWaitForMultipleObjectsEx (with MWMO_INPUTAVAILABLE)
                // until the STA thread signals doneEvent so synchronous cross-thread owner messages
                // (WM_ENABLE, WM_ACTIVATE, WM_NCACTIVATE, WM_PAINT) process cleanly without deadlock.
                while (true)
                {
                    uint waitResult = MsgWaitForMultipleObjectsEx(
                        1,
                        ref doneEvent,
                        Win32Native.INFINITE,
                        Win32Native.QS_ALLINPUT,
                        MwmoInputAvailable);

                    if (waitResult == Win32Native.WAIT_OBJECT_0)
                    {
                        completedViaKernelEvent = true;
                        break;
                    }

                    if (waitResult == Win32Native.WAIT_OBJECT_0 + 1)
                    {
                        PumpPendingMessages(ref sawQuitMessage, ref quitExitCode);
                        continue;
                    }

                    // WAIT_FAILED or unexpected wait status: fall through to bounded-timeout pump
                    // instead of blocking directly on staThread.Join() while validOwner needs pumping.
                    break;
                }
            }

            if (!completedViaKernelEvent)
            {
                // Fallback when CreateEventW returned IntPtr.Zero (or kernel-handle wait failed):
                // keep pumping Win32 messages with a short timeout until ManualResetEventSlim signals
                // completion so IModalWindow::Show(validOwner) can never deadlock against staThread.Join().
                while (!doneSignal.IsSet)
                {
                    PumpPendingMessages(ref sawQuitMessage, ref quitExitCode);
                    if (doneSignal.IsSet)
                        break;

                    uint waitResult = MsgWaitForMultipleObjectsExNoHandles(
                        0,
                        IntPtr.Zero,
                        FallbackPumpTimeoutMs,
                        Win32Native.QS_ALLINPUT,
                        MwmoInputAvailable);

                    if (waitResult == Win32Native.WAIT_OBJECT_0)
                    {
                        PumpPendingMessages(ref sawQuitMessage, ref quitExitCode);
                    }
                    else if (waitResult == WaitFailed)
                    {
                        doneSignal.Wait((int)FallbackPumpTimeoutMs);
                    }
                }
            }

            staThread.Join();
            return result;
        }
        finally
        {
            if (doneEvent != IntPtr.Zero)
            {
                try
                {
                    Win32Native.CloseHandle(doneEvent);
                }
                catch
                {
                    // Ignore handle teardown errors.
                }
            }

            if (ownerBelongsToCallerThread && wasOwnerEnabled && Win32Native.IsWindow(validOwner))
            {
                try
                {
                    Win32Native.EnableWindow(validOwner, true);
                    Win32Native.SetForegroundWindow(validOwner);
                }
                catch
                {
                    // Ignore owner restore errors if the window is closing.
                }
            }

            if (sawQuitMessage)
            {
                try
                {
                    Win32Native.PostQuitMessage(quitExitCode);
                }
                catch
                {
                    // Ignore quit repost errors.
                }
            }
        }
    }

    private static void PumpPendingMessages(ref bool sawQuitMessage, ref int quitExitCode)
    {
        while (Win32Native.PeekMessageW(out Win32Native.MSG msg, IntPtr.Zero, 0, 0, Win32Native.PM_REMOVE))
        {
            if (msg.message == Win32Native.WM_QUIT)
            {
                sawQuitMessage = true;
                quitExitCode = unchecked((int)msg.wParam.ToInt64());
                continue;
            }

            Win32Native.TranslateMessage(ref msg);
            Win32Native.DispatchMessageW(ref msg);
        }
    }

    private static MacFileDialogResult ShowFolderPickerOnInitializedStaThread(
        MacFolderPickerOptions options,
        bool isStaCompatible)
    {
        if (isStaCompatible && TryShowVistaFolderDialog(options, out MacFileDialogResult vistaResult))
            return vistaResult;

        return ShowLegacyBrowseFolderDialog(options, isStaCompatible);
    }

    private static bool TryShowVistaOpenFileDialog(MacOpenFileOptions options, out MacFileDialogResult result)
    {
        result = MacFileDialogResult.Cancelled;
        IntPtr dialogPtr = IntPtr.Zero;
        IntPtr initialFolderItem = IntPtr.Zero;
        IntPtr resultItem = IntPtr.Zero;
        IntPtr resultsArray = IntPtr.Zero;
        bool showAttempted = false;

        try
        {
            Guid clsid = ClsidFileOpenDialog;
            Guid iid = IidFileOpenDialog;
            int hr = Win32Native.CoCreateInstance(
                ref clsid,
                IntPtr.Zero,
                Win32Native.CLSCTX_INPROC_SERVER,
                ref iid,
                out dialogPtr);

            if (hr < 0 || dialogPtr == IntPtr.Zero)
                return false;

            hr = FileDialogGetOptions(dialogPtr, out uint currentOptions);
            if (hr < 0)
                return false;

            uint desiredOptions = (currentOptions & ~FosPickFolders) |
                                  FosForceFileSystem |
                                  FosFileMustExist |
                                  FosPathMustExist |
                                  FosNoChangeDir;
            if (options.AllowMultiple)
                desiredOptions |= FosAllowMultiSelect;
            else
                desiredOptions &= ~FosAllowMultiSelect;

            hr = FileDialogSetOptions(dialogPtr, desiredOptions);
            if (hr < 0)
                return false;

            if (!string.IsNullOrWhiteSpace(options.Title))
            {
                FileDialogSetTitle(dialogPtr, options.Title!);
            }

            ApplyFileTypes(dialogPtr, options.Filters);
            TrySetInitialFolder(dialogPtr, options.InitialDirectory, out initialFolderItem);

            showAttempted = true;
            int showHr = ModalWindowShow(dialogPtr, ResolveValidOwner(options.OwnerHandle));
            if (showHr == HresultErrorCancelled || showHr != 0)
            {
                result = MacFileDialogResult.Cancelled;
                return true;
            }

            if (options.AllowMultiple)
            {
                hr = FileOpenDialogGetResults(dialogPtr, out resultsArray);
                if (hr < 0 || resultsArray == IntPtr.Zero)
                {
                    result = MacFileDialogResult.Cancelled;
                    return true;
                }

                hr = ShellItemArrayGetCount(resultsArray, out uint itemCount);
                if (hr < 0 || itemCount == 0)
                {
                    result = MacFileDialogResult.Cancelled;
                    return true;
                }

                var paths = new List<string>(itemCount <= 4096u ? (int)itemCount : 4096);
                for (uint i = 0; i < itemCount; i++)
                {
                    IntPtr itemPtr = IntPtr.Zero;
                    try
                    {
                        if (ShellItemArrayGetItemAt(resultsArray, i, out itemPtr) == 0 &&
                            itemPtr != IntPtr.Zero &&
                            TryGetShellItemFileSystemPath(itemPtr, out string? itemPath) &&
                            !string.IsNullOrWhiteSpace(itemPath))
                        {
                            paths.Add(itemPath!);
                        }
                    }
                    finally
                    {
                        ReleaseComObject(itemPtr);
                    }
                }

                result = paths.Count > 0
                    ? new MacFileDialogResult(true, paths)
                    : MacFileDialogResult.Cancelled;
                return true;
            }

            hr = FileDialogGetResult(dialogPtr, out resultItem);
            if (hr < 0 || resultItem == IntPtr.Zero)
            {
                result = MacFileDialogResult.Cancelled;
                return true;
            }

            result = TryGetShellItemFileSystemPath(resultItem, out string? selectedPath) &&
                     !string.IsNullOrWhiteSpace(selectedPath)
                ? new MacFileDialogResult(true, new[] { selectedPath! })
                : MacFileDialogResult.Cancelled;
            return true;
        }
        catch
        {
            result = MacFileDialogResult.Cancelled;
            return showAttempted;
        }
        finally
        {
            ReleaseComObject(resultsArray);
            ReleaseComObject(resultItem);
            ReleaseComObject(initialFolderItem);
            ReleaseComObject(dialogPtr);
        }
    }

    private static bool TryShowVistaSaveFileDialog(MacSaveFileOptions options, out MacFileDialogResult result)
    {
        result = MacFileDialogResult.Cancelled;
        IntPtr dialogPtr = IntPtr.Zero;
        IntPtr initialFolderItem = IntPtr.Zero;
        IntPtr resultItem = IntPtr.Zero;
        bool showAttempted = false;

        try
        {
            Guid clsid = ClsidFileSaveDialog;
            Guid iid = IidFileSaveDialog;
            int hr = Win32Native.CoCreateInstance(
                ref clsid,
                IntPtr.Zero,
                Win32Native.CLSCTX_INPROC_SERVER,
                ref iid,
                out dialogPtr);

            if (hr < 0 || dialogPtr == IntPtr.Zero)
                return false;

            hr = FileDialogGetOptions(dialogPtr, out uint currentOptions);
            if (hr < 0)
                return false;

            uint desiredOptions = (currentOptions & ~(FosPickFolders | FosAllowMultiSelect)) |
                                  FosForceFileSystem |
                                  FosOverwritePrompt |
                                  FosPathMustExist |
                                  FosNoReadOnlyReturn |
                                  FosNoChangeDir;
            hr = FileDialogSetOptions(dialogPtr, desiredOptions);
            if (hr < 0)
                return false;

            if (!string.IsNullOrWhiteSpace(options.Title))
            {
                FileDialogSetTitle(dialogPtr, options.Title!);
            }

            ApplyFileTypes(dialogPtr, options.Filters);

            string? defaultExt = NormalizeDefaultExtension(options.DefaultExtension);
            if (!string.IsNullOrEmpty(defaultExt))
            {
                FileDialogSetDefaultExtension(dialogPtr, defaultExt!);
            }

            if (!string.IsNullOrWhiteSpace(options.SuggestedFileName))
            {
                FileDialogSetFileName(dialogPtr, options.SuggestedFileName!.Trim());
            }

            TrySetInitialFolder(dialogPtr, options.InitialDirectory, out initialFolderItem);

            showAttempted = true;
            int showHr = ModalWindowShow(dialogPtr, ResolveValidOwner(options.OwnerHandle));
            if (showHr == HresultErrorCancelled || showHr != 0)
            {
                result = MacFileDialogResult.Cancelled;
                return true;
            }

            hr = FileDialogGetResult(dialogPtr, out resultItem);
            if (hr < 0 || resultItem == IntPtr.Zero)
            {
                result = MacFileDialogResult.Cancelled;
                return true;
            }

            result = TryGetShellItemFileSystemPath(resultItem, out string? selectedPath) &&
                     !string.IsNullOrWhiteSpace(selectedPath)
                ? new MacFileDialogResult(true, new[] { selectedPath! })
                : MacFileDialogResult.Cancelled;
            return true;
        }
        catch
        {
            result = MacFileDialogResult.Cancelled;
            return showAttempted;
        }
        finally
        {
            ReleaseComObject(resultItem);
            ReleaseComObject(initialFolderItem);
            ReleaseComObject(dialogPtr);
        }
    }

    private static bool TryShowVistaFolderDialog(MacFolderPickerOptions options, out MacFileDialogResult result)
    {
        result = MacFileDialogResult.Cancelled;
        IntPtr dialogPtr = IntPtr.Zero;
        IntPtr initialFolderItem = IntPtr.Zero;
        IntPtr resultItem = IntPtr.Zero;

        try
        {
            Guid clsid = ClsidFileOpenDialog;
            Guid iid = IidFileOpenDialog;
            int hr = Win32Native.CoCreateInstance(
                ref clsid,
                IntPtr.Zero,
                Win32Native.CLSCTX_INPROC_SERVER,
                ref iid,
                out dialogPtr);

            if (hr < 0 || dialogPtr == IntPtr.Zero)
                return false;

            hr = FileDialogGetOptions(dialogPtr, out uint currentOptions);
            if (hr < 0)
                return false;

            uint desiredOptions = currentOptions |
                                  FosPickFolders |
                                  FosForceFileSystem |
                                  FosNoChangeDir |
                                  FosPathMustExist;
            hr = FileDialogSetOptions(dialogPtr, desiredOptions);
            if (hr < 0)
                return false;

            if (!string.IsNullOrWhiteSpace(options.Title))
            {
                FileDialogSetTitle(dialogPtr, options.Title!);
            }

            TrySetInitialFolder(dialogPtr, options.InitialDirectory, out initialFolderItem);

            int showHr = ModalWindowShow(dialogPtr, ResolveValidOwner(options.OwnerHandle));
            if (showHr == HresultErrorCancelled)
            {
                result = MacFileDialogResult.Cancelled;
                return true;
            }

            if (showHr < 0)
                return false;

            hr = FileDialogGetResult(dialogPtr, out resultItem);
            if (hr < 0 || resultItem == IntPtr.Zero)
            {
                result = MacFileDialogResult.Cancelled;
                return true;
            }

            result = TryGetShellItemFileSystemPath(resultItem, out string? selectedPath) &&
                     !string.IsNullOrWhiteSpace(selectedPath)
                ? new MacFileDialogResult(true, new[] { selectedPath! })
                : MacFileDialogResult.Cancelled;
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            ReleaseComObject(resultItem);
            ReleaseComObject(initialFolderItem);
            ReleaseComObject(dialogPtr);
        }
    }

    private static void ApplyFileTypes(
        IntPtr dialogPtr,
        IReadOnlyList<MacFileDialogFilter>? filters)
    {
        IReadOnlyList<(string DisplayName, string Spec)> specs = BuildComFilterSpecs(filters);
        int hr = SetComFilterSpecs(dialogPtr, specs);
        if (hr < 0 && !ReferenceEquals(specs, DefaultComFilterSpecs))
        {
            hr = SetComFilterSpecs(dialogPtr, DefaultComFilterSpecs);
        }

        if (hr >= 0)
        {
            FileDialogSetFileTypeIndex(dialogPtr, 1);
        }
    }

    private static unsafe int SetComFilterSpecs(
        IntPtr dialogPtr,
        IReadOnlyList<(string DisplayName, string Spec)> specs)
    {
        if (specs.Count == 0)
            return 0;

        int count = specs.Count;
        var nativeSpecs = new ComDlgFilterSpec[count];
        try
        {
            for (int i = 0; i < count; i++)
            {
                nativeSpecs[i].pszName = Marshal.StringToCoTaskMemUni(specs[i].DisplayName);
                nativeSpecs[i].pszSpec = Marshal.StringToCoTaskMemUni(specs[i].Spec);
            }

            fixed (ComDlgFilterSpec* specsPtr = nativeSpecs)
            {
                return FileDialogSetFileTypes(dialogPtr, (uint)count, (IntPtr)specsPtr);
            }
        }
        finally
        {
            for (int i = 0; i < count; i++)
            {
                if (nativeSpecs[i].pszName != IntPtr.Zero)
                    Marshal.FreeCoTaskMem(nativeSpecs[i].pszName);
                if (nativeSpecs[i].pszSpec != IntPtr.Zero)
                    Marshal.FreeCoTaskMem(nativeSpecs[i].pszSpec);
            }
        }
    }

    private static void TrySetInitialFolder(IntPtr dialogPtr, string? initialDirectory, out IntPtr initialFolderItem)
    {
        initialFolderItem = IntPtr.Zero;
        if (string.IsNullOrWhiteSpace(initialDirectory))
            return;

        string trimmedDir = initialDirectory!.Trim();
        string candidatePath = trimmedDir;
        if (!candidatePath.StartsWith("::", StringComparison.Ordinal))
        {
            try
            {
                candidatePath = Path.GetFullPath(candidatePath);
            }
            catch
            {
                candidatePath = trimmedDir.Replace('/', '\\');
            }
        }

        Guid shellItemIid = IidShellItem;
        int hr = SHCreateItemFromParsingName(candidatePath, IntPtr.Zero, ref shellItemIid, out IntPtr folderItem);
        if (hr == 0 && folderItem != IntPtr.Zero)
        {
            initialFolderItem = folderItem;
            FileDialogSetFolder(dialogPtr, initialFolderItem);
        }
        else if (folderItem != IntPtr.Zero)
        {
            ReleaseComObject(folderItem);
        }
    }

    private static bool TryGetShellItemFileSystemPath(IntPtr shellItem, out string? path)
    {
        path = null;
        if (shellItem == IntPtr.Zero)
            return false;

        IntPtr displayNamePtr = IntPtr.Zero;
        try
        {
            int hr = ShellItemGetDisplayName(shellItem, SigdnFileSysPath, out displayNamePtr);
            if (hr < 0 || displayNamePtr == IntPtr.Zero)
                return false;

            string? resolved = Marshal.PtrToStringUni(displayNamePtr);
            if (string.IsNullOrWhiteSpace(resolved))
                return false;

            path = resolved;
            return true;
        }
        finally
        {
            if (displayNamePtr != IntPtr.Zero)
                Win32Native.CoTaskMemFree(displayNamePtr);
        }
    }

    private static MacFileDialogResult ShowLegacyOpenFileDialog(MacOpenFileOptions options)
    {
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
                lStructSize = GetOpenFileNameStructSize(),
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

    private static MacFileDialogResult ShowLegacySaveFileDialog(MacSaveFileOptions options)
    {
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
                lStructSize = GetOpenFileNameStructSize(),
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

    private static MacFileDialogResult ShowLegacyBrowseFolderDialog(
        MacFolderPickerOptions options,
        bool isStaCompatible)
    {
        IntPtr displayNamePtr = IntPtr.Zero;
        IntPtr titlePtr = IntPtr.Zero;
        IntPtr initialDirPtr = IntPtr.Zero;
        IntPtr pidl = IntPtr.Zero;

        try
        {
            displayNamePtr = AllocateZeroedUnicodeBuffer(FolderPathBufferChars);
            if (!string.IsNullOrWhiteSpace(options.Title))
                titlePtr = Marshal.StringToHGlobalUni(options.Title);

#if NET8_0_OR_GREATER
            IntPtr callbackPtr = IntPtr.Zero;
            if (!string.IsNullOrWhiteSpace(options.InitialDirectory))
            {
                initialDirPtr = Marshal.StringToHGlobalUni(options.InitialDirectory);
                unsafe
                {
                    callbackPtr = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, IntPtr, int>)&BrowseInitialDirectoryCallbackNative;
                }
            }
#else
            Win32Native.BrowseCallbackProc? callback = null;
            if (!string.IsNullOrWhiteSpace(options.InitialDirectory))
            {
                initialDirPtr = Marshal.StringToHGlobalUni(options.InitialDirectory);
                callback = BrowseInitialDirectoryCallback;
            }
            IntPtr callbackPtr = callback != null
                ? Marshal.GetFunctionPointerForDelegate<Win32Native.BrowseCallbackProc>(callback)
                : IntPtr.Zero;
#endif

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
                lpfn = callbackPtr,
                lParam = initialDirPtr
            };

            pidl = Win32Native.SHBrowseForFolderW(ref bi);
#if !NET8_0_OR_GREATER
            GC.KeepAlive(callback);
#endif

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
        }
    }

    private static unsafe uint GetOpenFileNameStructSize() => (uint)sizeof(Win32Native.OPENFILENAMEW);

#if NET8_0_OR_GREATER
    private static unsafe IntPtr GetComVtableSlot(IntPtr comPtr, int slotIndex)
    {
        if (comPtr == IntPtr.Zero)
            return IntPtr.Zero;

        IntPtr* vtable = *(IntPtr**)comPtr;
        return vtable != null ? vtable[slotIndex] : IntPtr.Zero;
    }

    private static unsafe int ModalWindowShow(IntPtr dialogPtr, IntPtr hwndOwner)
    {
        IntPtr fn = GetComVtableSlot(dialogPtr, 3);
        return fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)fn)(dialogPtr, hwndOwner)
            : Win32Native.E_POINTER;
    }

    private static unsafe int FileDialogSetFileTypes(IntPtr dialogPtr, uint cFileTypes, IntPtr rgFilterSpec)
    {
        IntPtr fn = GetComVtableSlot(dialogPtr, 4);
        return fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int>)fn)(dialogPtr, cFileTypes, rgFilterSpec)
            : Win32Native.E_POINTER;
    }

    private static unsafe int FileDialogSetFileTypeIndex(IntPtr dialogPtr, uint iFileType)
    {
        IntPtr fn = GetComVtableSlot(dialogPtr, 5);
        return fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)fn)(dialogPtr, iFileType)
            : Win32Native.E_POINTER;
    }

    private static unsafe int FileDialogSetOptions(IntPtr dialogPtr, uint fos)
    {
        IntPtr fn = GetComVtableSlot(dialogPtr, 9);
        return fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)fn)(dialogPtr, fos)
            : Win32Native.E_POINTER;
    }

    private static unsafe int FileDialogGetOptions(IntPtr dialogPtr, out uint pfos)
    {
        uint options = 0;
        IntPtr fn = GetComVtableSlot(dialogPtr, 10);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)fn)(dialogPtr, &options)
            : Win32Native.E_POINTER;
        pfos = options;
        return hr;
    }

    private static unsafe int FileDialogSetFolder(IntPtr dialogPtr, IntPtr psi)
    {
        IntPtr fn = GetComVtableSlot(dialogPtr, 12);
        return fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)fn)(dialogPtr, psi)
            : Win32Native.E_POINTER;
    }

    private static unsafe int FileDialogSetFileName(IntPtr dialogPtr, string name)
    {
        IntPtr fn = GetComVtableSlot(dialogPtr, 15);
        if (fn == IntPtr.Zero)
            return Win32Native.E_POINTER;

        fixed (char* namePtr = name)
        {
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)fn)(dialogPtr, (IntPtr)namePtr);
        }
    }

    private static unsafe int FileDialogSetTitle(IntPtr dialogPtr, string title)
    {
        IntPtr fn = GetComVtableSlot(dialogPtr, 17);
        if (fn == IntPtr.Zero)
            return Win32Native.E_POINTER;

        fixed (char* titlePtr = title)
        {
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)fn)(dialogPtr, (IntPtr)titlePtr);
        }
    }

    private static unsafe int FileDialogGetResult(IntPtr dialogPtr, out IntPtr ppsi)
    {
        IntPtr item = IntPtr.Zero;
        IntPtr fn = GetComVtableSlot(dialogPtr, 20);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)fn)(dialogPtr, &item)
            : Win32Native.E_POINTER;
        ppsi = item;
        return hr;
    }

    private static unsafe int FileDialogSetDefaultExtension(IntPtr dialogPtr, string defaultExtension)
    {
        IntPtr fn = GetComVtableSlot(dialogPtr, 22);
        if (fn == IntPtr.Zero)
            return Win32Native.E_POINTER;

        fixed (char* extPtr = defaultExtension)
        {
            return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)fn)(dialogPtr, (IntPtr)extPtr);
        }
    }

    private static unsafe int FileOpenDialogGetResults(IntPtr dialogPtr, out IntPtr ppenum)
    {
        IntPtr arrayPtr = IntPtr.Zero;
        IntPtr fn = GetComVtableSlot(dialogPtr, 27);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)fn)(dialogPtr, &arrayPtr)
            : Win32Native.E_POINTER;
        ppenum = arrayPtr;
        return hr;
    }

    private static unsafe int ShellItemGetDisplayName(IntPtr shellItem, uint sigdnName, out IntPtr ppszName)
    {
        IntPtr namePtr = IntPtr.Zero;
        IntPtr fn = GetComVtableSlot(shellItem, 5);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)fn)(shellItem, sigdnName, &namePtr)
            : Win32Native.E_POINTER;
        ppszName = namePtr;
        return hr;
    }

    private static unsafe int ShellItemArrayGetCount(IntPtr shellItemArray, out uint pdwNumItems)
    {
        uint count = 0;
        IntPtr fn = GetComVtableSlot(shellItemArray, 7);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)fn)(shellItemArray, &count)
            : Win32Native.E_POINTER;
        pdwNumItems = count;
        return hr;
    }

    private static unsafe int ShellItemArrayGetItemAt(IntPtr shellItemArray, uint dwIndex, out IntPtr ppsi)
    {
        IntPtr itemPtr = IntPtr.Zero;
        IntPtr fn = GetComVtableSlot(shellItemArray, 8);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)fn)(shellItemArray, dwIndex, &itemPtr)
            : Win32Native.E_POINTER;
        ppsi = itemPtr;
        return hr;
    }

    private static unsafe void ReleaseComObject(IntPtr comPtr)
    {
        if (comPtr == IntPtr.Zero)
            return;

        try
        {
            IntPtr fn = GetComVtableSlot(comPtr, 2);
            if (fn != IntPtr.Zero)
                ((delegate* unmanaged[Stdcall]<IntPtr, uint>)fn)(comPtr);
        }
        catch
        {
            // Ignore COM release errors during dialog teardown.
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static int BrowseInitialDirectoryCallbackNative(IntPtr hwnd, uint uMsg, IntPtr lParam, IntPtr lpData)
    {
        try
        {
            return BrowseInitialDirectoryCallback(hwnd, uMsg, lParam, lpData);
        }
        catch
        {
            return 0;
        }
    }
#else
    private static int ModalWindowShow(IntPtr dialogPtr, IntPtr hwndOwner) =>
        GetComVtableDelegate<ModalWindowShowDelegate>(dialogPtr, 3)(dialogPtr, hwndOwner);

    private static int FileDialogSetFileTypes(IntPtr dialogPtr, uint cFileTypes, IntPtr rgFilterSpec) =>
        GetComVtableDelegate<FileDialogSetFileTypesDelegate>(dialogPtr, 4)(dialogPtr, cFileTypes, rgFilterSpec);

    private static int FileDialogSetFileTypeIndex(IntPtr dialogPtr, uint iFileType) =>
        GetComVtableDelegate<FileDialogSetFileTypeIndexDelegate>(dialogPtr, 5)(dialogPtr, iFileType);

    private static int FileDialogSetOptions(IntPtr dialogPtr, uint fos) =>
        GetComVtableDelegate<FileDialogSetOptionsDelegate>(dialogPtr, 9)(dialogPtr, fos);

    private static int FileDialogGetOptions(IntPtr dialogPtr, out uint pfos) =>
        GetComVtableDelegate<FileDialogGetOptionsDelegate>(dialogPtr, 10)(dialogPtr, out pfos);

    private static int FileDialogSetFolder(IntPtr dialogPtr, IntPtr psi) =>
        GetComVtableDelegate<FileDialogSetFolderDelegate>(dialogPtr, 12)(dialogPtr, psi);

    private static int FileDialogSetFileName(IntPtr dialogPtr, string name) =>
        GetComVtableDelegate<FileDialogSetFileNameDelegate>(dialogPtr, 15)(dialogPtr, name);

    private static int FileDialogSetTitle(IntPtr dialogPtr, string title) =>
        GetComVtableDelegate<FileDialogSetTitleDelegate>(dialogPtr, 17)(dialogPtr, title);

    private static int FileDialogGetResult(IntPtr dialogPtr, out IntPtr ppsi) =>
        GetComVtableDelegate<FileDialogGetResultDelegate>(dialogPtr, 20)(dialogPtr, out ppsi);

    private static int FileDialogSetDefaultExtension(IntPtr dialogPtr, string defaultExtension) =>
        GetComVtableDelegate<FileDialogSetDefaultExtensionDelegate>(dialogPtr, 22)(dialogPtr, defaultExtension);

    private static int FileOpenDialogGetResults(IntPtr dialogPtr, out IntPtr ppenum) =>
        GetComVtableDelegate<FileOpenDialogGetResultsDelegate>(dialogPtr, 27)(dialogPtr, out ppenum);

    private static int ShellItemGetDisplayName(IntPtr shellItem, uint sigdnName, out IntPtr ppszName) =>
        GetComVtableDelegate<ShellItemGetDisplayNameDelegate>(shellItem, 5)(shellItem, sigdnName, out ppszName);

    private static int ShellItemArrayGetCount(IntPtr shellItemArray, out uint pdwNumItems) =>
        GetComVtableDelegate<ShellItemArrayGetCountDelegate>(shellItemArray, 7)(shellItemArray, out pdwNumItems);

    private static int ShellItemArrayGetItemAt(IntPtr shellItemArray, uint dwIndex, out IntPtr ppsi) =>
        GetComVtableDelegate<ShellItemArrayGetItemAtDelegate>(shellItemArray, 8)(shellItemArray, dwIndex, out ppsi);

    private static T GetComVtableDelegate<T>(IntPtr comPtr, int slotIndex) where T : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comPtr);
        IntPtr fnPtr = Marshal.ReadIntPtr(vtable, slotIndex * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<T>(fnPtr);
    }

    private static void ReleaseComObject(IntPtr comPtr)
    {
        if (comPtr == IntPtr.Zero)
            return;

        try
        {
            var release = GetComVtableDelegate<ComReleaseDelegate>(comPtr, 2);
            release(comPtr);
        }
        catch
        {
            // Ignore COM release errors during dialog teardown.
        }
    }
#endif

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
