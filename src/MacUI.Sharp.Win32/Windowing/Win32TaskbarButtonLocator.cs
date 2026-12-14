using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Describes a single taskbar button candidate discovered on a Windows taskbar (<c>Shell_TrayWnd</c>
/// or <c>Shell_SecondaryTrayWnd</c>) via UI Automation.
/// </summary>
public readonly struct Win32TaskbarButtonCandidate
{
    public Win32TaskbarButtonCandidate(
        string name,
        string automationId,
        string className,
        int controlType,
        bool isOffscreen,
        MacRect boundingRect)
    {
        Name = name ?? string.Empty;
        AutomationId = automationId ?? string.Empty;
        ClassName = className ?? string.Empty;
        ControlType = controlType;
        IsOffscreen = isOffscreen;
        BoundingRect = boundingRect;
    }

    public string Name { get; }
    public string AutomationId { get; }
    public string ClassName { get; }
    public int ControlType { get; }
    public bool IsOffscreen { get; }
    public MacRect BoundingRect { get; }
}

/// <summary>
/// Pure, deterministic matching helper that selects the taskbar button corresponding to a specific
/// Win32 application window across Windows 10 (<c>MSTaskListWClass</c>) and Windows 11
/// (<c>Taskbar.TaskListButtonAutomationPeer</c>) taskbars, in any OS display language.
/// Safe to execute in headless unit tests on all platforms.
/// </summary>
public static class Win32TaskbarButtonMatcher
{
    public const int UiaButtonControlTypeId = 50000;
    public const int UiaMenuItemControlTypeId = 50011;
    public const int UiaTabItemControlTypeId = 50019;

    private const float MinButtonExtentPx = 12f;
    private const float MaxButtonWidthPx = 480f;
    private const float MaxButtonHeightPx = 240f;

    private static readonly string[] ExcludedAutomationIds =
    {
        "StartButton",
        "SearchButton",
        "TaskViewButton",
        "WidgetsButton",
        "ChatButton",
        "ShowDesktopButton",
        "SystemTrayIcon",
        "ClockButton",
        "NotificationCenterButton",
        "ActionCenterButton",
        "ControlCenterButton",
        "InputIndicatorButton",
        "LanguageButton",
        "ChevronButton"
    };

    private static readonly string[] ExcludedClassNames =
    {
        "Start",
        "TrayButton",
        "TrayClockWClass",
        "TrayShowDesktopButtonWClass",
        "SystemTray.NormalButton",
        "SystemTray.OmniButton",
        "SystemTray.ChevronButton",
        "Taskbar.ExperienceToggleButton"
    };

    /// <summary>
    /// Selects the highest-confidence taskbar button matching <paramref name="windowTitle"/>,
    /// <paramref name="processName"/>, and <paramref name="executableFileName"/> from
    /// <paramref name="candidates"/>.
    /// </summary>
    public static bool TrySelectBestButton(
        IReadOnlyList<Win32TaskbarButtonCandidate> candidates,
        string? windowTitle,
        string? processName,
        string? executableFileName,
        MacRect taskbarBounds,
        out MacRect buttonRect)
    {
        buttonRect = MacRect.Empty;
        if (candidates == null || candidates.Count == 0)
            return false;

        string cleanTitle = (windowTitle ?? string.Empty).Trim();
        string cleanProc = (processName ?? string.Empty).Trim();
        string cleanExe = (executableFileName ?? string.Empty).Trim();
        string cleanExeNoExt = !string.IsNullOrEmpty(cleanExe)
            ? Path.GetFileNameWithoutExtension(cleanExe)
            : cleanProc;

        bool hasTaskbarBounds = IsFiniteRect(taskbarBounds) && taskbarBounds.Width > 0f && taskbarBounds.Height > 0f;
        int bestScore = 0;
        MacRect bestRect = MacRect.Empty;

        for (int i = 0; i < candidates.Count; i++)
        {
            Win32TaskbarButtonCandidate c = candidates[i];
            if (c.IsOffscreen)
                continue;

            if (!IsSupportedTaskbarItemControlType(c.ControlType))
                continue;

            if (!IsPlausibleButtonRect(c.BoundingRect, taskbarBounds, hasTaskbarBounds))
                continue;

            if (IsExcludedShellChrome(c))
                continue;

            int score = ScoreCandidate(c, cleanTitle, cleanProc, cleanExe, cleanExeNoExt);
            if (score > bestScore)
            {
                bestScore = score;
                bestRect = c.BoundingRect;
            }
        }

        if (bestScore <= 0)
            return false;

        buttonRect = bestRect;
        return true;
    }

    private static bool IsSupportedTaskbarItemControlType(int controlType) =>
        controlType == UiaButtonControlTypeId ||
        controlType == UiaMenuItemControlTypeId ||
        controlType == UiaTabItemControlTypeId;

    private static bool IsPlausibleButtonRect(MacRect rect, MacRect taskbarBounds, bool hasTaskbarBounds)
    {
        if (!IsFiniteRect(rect))
            return false;

        if (rect.Width < MinButtonExtentPx || rect.Height < MinButtonExtentPx ||
            rect.Width > MaxButtonWidthPx || rect.Height > MaxButtonHeightPx)
        {
            return false;
        }

        if (!hasTaskbarBounds)
            return true;

        // Require the button center to fall inside (or within 6px tolerance of) the taskbar strip.
        const float tolerance = 6f;
        float cx = rect.CenterX;
        float cy = rect.CenterY;
        return cx >= taskbarBounds.Left - tolerance &&
               cx <= taskbarBounds.Right + tolerance &&
               cy >= taskbarBounds.Top - tolerance &&
               cy <= taskbarBounds.Bottom + tolerance;
    }

    private static bool IsExcludedShellChrome(Win32TaskbarButtonCandidate candidate)
    {
        if (!string.IsNullOrEmpty(candidate.AutomationId))
        {
            for (int i = 0; i < ExcludedAutomationIds.Length; i++)
            {
                if (string.Equals(candidate.AutomationId, ExcludedAutomationIds[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        if (!string.IsNullOrEmpty(candidate.ClassName))
        {
            for (int i = 0; i < ExcludedClassNames.Length; i++)
            {
                if (string.Equals(candidate.ClassName, ExcludedClassNames[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        return false;
    }

    private static int ScoreCandidate(
        Win32TaskbarButtonCandidate c,
        string windowTitle,
        string processName,
        string exeFileName,
        string exeNoExt)
    {
        string name = (c.Name ?? string.Empty).Trim();
        string autoId = (c.AutomationId ?? string.Empty).Trim();
        string cls = (c.ClassName ?? string.Empty).Trim();

        bool isWin11TaskButton =
            cls.IndexOf("TaskListButton", StringComparison.OrdinalIgnoreCase) >= 0 ||
            autoId.StartsWith("Appid:", StringComparison.OrdinalIgnoreCase);

        bool autoIdMatchesApp =
            (!string.IsNullOrEmpty(exeFileName) && ContainsToken(autoId, exeFileName)) ||
            (!string.IsNullOrEmpty(exeNoExt) && exeNoExt.Length >= 2 && ContainsToken(autoId, exeNoExt)) ||
            (!string.IsNullOrEmpty(processName) && processName.Length >= 2 && ContainsToken(autoId, processName));

        bool titleExactOrPrefix = MatchesWindowTitle(name, windowTitle, out bool titleSubstringOnly);
        bool nameMatchesProcess =
            (!string.IsNullOrEmpty(processName) && processName.Length >= 2 && ContainsToken(name, processName)) ||
            (!string.IsNullOrEmpty(exeNoExt) && exeNoExt.Length >= 2 && ContainsToken(name, exeNoExt));

        int score = 0;

        if (autoIdMatchesApp && titleExactOrPrefix)
            score = 120;
        else if (autoIdMatchesApp && titleSubstringOnly)
            score = 110;
        else if (titleExactOrPrefix)
            score = 95;
        else if (autoIdMatchesApp)
            score = 85;
        else if (titleSubstringOnly)
            score = 75;
        else if (nameMatchesProcess)
            score = 60;

        if (score > 0 && isWin11TaskButton)
            score += 5;

        return score;
    }

    private static bool MatchesWindowTitle(string candidateName, string windowTitle, out bool substringMatch)
    {
        substringMatch = false;
        if (string.IsNullOrEmpty(candidateName) || string.IsNullOrEmpty(windowTitle))
            return false;

        if (string.Equals(candidateName, windowTitle, StringComparison.OrdinalIgnoreCase))
            return true;

        // Windows 10 & Windows 11 append localized running window counts after " - ", e.g.:
        //   "MacUI.Sharp Demo - 1 running window"
        //   "MacUI.Sharp 示例 - 1 个运行窗口"
        //   "MacUI.Sharp Demo - 2 running windows"
        if (candidateName.StartsWith(windowTitle, StringComparison.OrdinalIgnoreCase) &&
            candidateName.Length > windowTitle.Length)
        {
            char next = candidateName[windowTitle.Length];
            if (next == ' ' || next == '-' || next == '\u2013' || next == '\u2014' || next == '(' || next == '\uFF08')
                return true;
        }

        if (windowTitle.Length >= 3 &&
            candidateName.IndexOf(windowTitle, StringComparison.OrdinalIgnoreCase) >= 0)
        {
            substringMatch = true;
        }

        return false;
    }

    private static bool ContainsToken(string haystack, string token)
    {
        if (string.IsNullOrEmpty(haystack) || string.IsNullOrEmpty(token))
            return false;

        int idx = haystack.IndexOf(token, StringComparison.OrdinalIgnoreCase);
        while (idx >= 0)
        {
            bool leftOk = idx == 0 || !char.IsLetterOrDigit(haystack[idx - 1]);
            int end = idx + token.Length;
            bool rightOk = end >= haystack.Length || !char.IsLetterOrDigit(haystack[end]);
            if (leftOk && rightOk)
                return true;

            idx = haystack.IndexOf(token, idx + 1, StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static bool IsFiniteRect(MacRect r) =>
        !float.IsNaN(r.X) && !float.IsInfinity(r.X) &&
        !float.IsNaN(r.Y) && !float.IsInfinity(r.Y) &&
        !float.IsNaN(r.Width) && !float.IsInfinity(r.Width) &&
        !float.IsNaN(r.Height) && !float.IsInfinity(r.Height);
}

/// <summary>
/// Locates the exact physical screen rectangle of a Win32 window's taskbar icon on Windows 10
/// and Windows 11 (both primary <c>Shell_TrayWnd</c> and multi-monitor <c>Shell_SecondaryTrayWnd</c>)
/// using a zero-dependency COM <c>IUIAutomation</c> cached batch query (single IPC round-trip, ~2–5 ms).
/// </summary>
internal static class Win32TaskbarButtonLocator
{
    private const int CoENotInitialized = unchecked((int)0x800401F0);
    private const int TreeScopeDescendants = 4;
    private const int AutomationElementModeNone = 0;

    private const int UiaBoundingRectanglePropertyId = 30001;
    private const int UiaControlTypePropertyId = 30003;
    private const int UiaNamePropertyId = 30005;
    private const int UiaAutomationIdPropertyId = 30011;
    private const int UiaClassNamePropertyId = 30012;
    private const int UiaIsOffscreenPropertyId = 30022;

    private static readonly Guid ClsidCUIAutomation = new("FF48DBA4-60EF-4201-AA87-54103EEF594E");
    private static readonly Guid IidIUIAutomation = new("30CBE57D-D9D0-452A-AB13-7AC5AC4825EE");

#if !NET8_0_OR_GREATER
    // IUnknown
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate uint ComReleaseDelegate(IntPtr self);

    // IUIAutomation
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int UiaElementFromHandleDelegate(IntPtr self, IntPtr hwnd, out IntPtr element);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int UiaGetControlViewConditionDelegate(IntPtr self, out IntPtr condition);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int UiaCreateCacheRequestDelegate(IntPtr self, out IntPtr cacheRequest);

    // IUIAutomationCacheRequest
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CacheReqAddPropertyDelegate(IntPtr self, int propertyId);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int CacheReqPutAutomationElementModeDelegate(IntPtr self, int mode);

    // IUIAutomationElement
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ElemFindAllBuildCacheDelegate(
        IntPtr self,
        int scope,
        IntPtr condition,
        IntPtr cacheRequest,
        out IntPtr foundArray);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ElemGetCachedIntDelegate(IntPtr self, out int value);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ElemGetCachedBstrDelegate(IntPtr self, out IntPtr bstr);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ElemGetCachedRectDelegate(IntPtr self, out Win32Native.RECT rect);

    // IUIAutomationElementArray
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ArrayGetLengthDelegate(IntPtr self, out int length);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int ArrayGetElementDelegate(IntPtr self, int index, out IntPtr element);
#endif

    /// <summary>
    /// Attempts to locate the exact screen-space taskbar button rectangle for <paramref name="windowHwnd"/>,
    /// checking the taskbar on <paramref name="windowMonitorRect"/> first (multi-monitor support) and then
    /// the primary taskbar (<c>Shell_TrayWnd</c>).
    /// </summary>
    public static bool TryLocateTaskbarButtonRect(
        IntPtr windowHwnd,
        MacRect windowMonitorRect,
        MacDockEdge fallbackEdge,
        out MacRect buttonRect,
        out MacRect containingTaskbarRect,
        out MacDockEdge resolvedEdge)
    {
        buttonRect = MacRect.Empty;
        containingTaskbarRect = MacRect.Empty;
        resolvedEdge = fallbackEdge;

        if (!PlatformInfo.IsWindows || windowHwnd == IntPtr.Zero)
            return false;

        List<(IntPtr TrayHwnd, MacRect TrayRect, MacDockEdge TrayEdge)> trays =
            CollectOrderedTaskbarWindows(windowMonitorRect, fallbackEdge);

        if (trays.Count == 0)
            return false;

        string windowTitle = ReadWindowTitle(windowHwnd);
        GetProcessIdentifiers(out string processName, out string executableFileName);

        IntPtr uia = IntPtr.Zero;
        IntPtr condition = IntPtr.Zero;
        IntPtr cacheReq = IntPtr.Zero;
        bool initializedCom = false;

        try
        {
            Guid clsid = ClsidCUIAutomation;
            Guid iid = IidIUIAutomation;
            int hr = Win32Native.CoCreateInstance(ref clsid, IntPtr.Zero, Win32Native.CLSCTX_INPROC_SERVER, ref iid, out uia);
            if (hr == CoENotInitialized)
            {
                int initHr = Win32Native.CoInitializeEx(IntPtr.Zero, Win32Native.COINIT_APARTMENTTHREADED);
                initializedCom = initHr == 0 || initHr == 1;
                hr = Win32Native.CoCreateInstance(ref clsid, IntPtr.Zero, Win32Native.CLSCTX_INPROC_SERVER, ref iid, out uia);
            }

            if (hr < 0 || uia == IntPtr.Zero)
                return false;

            if (UiaGetControlViewCondition(uia, out condition) < 0 || condition == IntPtr.Zero)
                return false;

            if (UiaCreateCacheRequest(uia, out cacheReq) < 0 || cacheReq == IntPtr.Zero)
                return false;

            CacheReqAddProperty(cacheReq, UiaControlTypePropertyId);
            CacheReqAddProperty(cacheReq, UiaNamePropertyId);
            CacheReqAddProperty(cacheReq, UiaAutomationIdPropertyId);
            CacheReqAddProperty(cacheReq, UiaClassNamePropertyId);
            CacheReqAddProperty(cacheReq, UiaIsOffscreenPropertyId);
            CacheReqAddProperty(cacheReq, UiaBoundingRectanglePropertyId);

            // Disable live proxies so UIA returns pure cached snapshots in a single fast IPC call.
            CacheReqPutAutomationElementMode(cacheReq, AutomationElementModeNone);

            for (int t = 0; t < trays.Count; t++)
            {
                var (trayHwnd, trayRect, trayEdge) = trays[t];
                if (TryFindButtonOnTray(
                    uia,
                    trayHwnd,
                    trayRect,
                    condition,
                    cacheReq,
                    windowTitle,
                    processName,
                    executableFileName,
                    out MacRect matched))
                {
                    buttonRect = matched;
                    containingTaskbarRect = trayRect;
                    resolvedEdge = trayEdge;
                    return true;
                }
            }
        }
        catch
        {
            // Degrade cleanly to fallback positioning if UIA or shell is unavailable.
        }
        finally
        {
            ReleaseCom(ref cacheReq);
            ReleaseCom(ref condition);
            ReleaseCom(ref uia);
            if (initializedCom)
            {
                try { Win32Native.CoUninitialize(); } catch { }
            }
        }

        return false;
    }

    private static bool TryFindButtonOnTray(
        IntPtr uia,
        IntPtr trayHwnd,
        MacRect trayRect,
        IntPtr condition,
        IntPtr cacheReq,
        string windowTitle,
        string processName,
        string executableFileName,
        out MacRect buttonRect)
    {
        buttonRect = MacRect.Empty;
        IntPtr trayElem = IntPtr.Zero;
        IntPtr elemArray = IntPtr.Zero;

        try
        {
            if (UiaElementFromHandle(uia, trayHwnd, out trayElem) < 0 || trayElem == IntPtr.Zero)
                return false;

            if (ElemFindAllBuildCache(trayElem, TreeScopeDescendants, condition, cacheReq, out elemArray) < 0 ||
                elemArray == IntPtr.Zero)
            {
                return false;
            }

            if (ArrayGetLength(elemArray, out int count) < 0 || count <= 0)
                return false;

            int safeCount = Math.Min(count, 256);
            var candidates = new List<Win32TaskbarButtonCandidate>(Math.Min(safeCount, 64));

            for (int i = 0; i < safeCount; i++)
            {
                IntPtr elem = IntPtr.Zero;
                try
                {
                    if (ArrayGetElement(elemArray, i, out elem) < 0 || elem == IntPtr.Zero)
                        continue;

                    if (ElemGetCachedInt(elem, 53, out int ctrlType) < 0)
                        continue;

                    if (ctrlType != Win32TaskbarButtonMatcher.UiaButtonControlTypeId &&
                        ctrlType != Win32TaskbarButtonMatcher.UiaMenuItemControlTypeId &&
                        ctrlType != Win32TaskbarButtonMatcher.UiaTabItemControlTypeId)
                    {
                        continue;
                    }

                    bool isOffscreen = ElemGetCachedInt(elem, 70, out int offscreenVal) >= 0 && offscreenVal != 0;
                    if (isOffscreen)
                        continue;

                    if (ElemGetCachedRect(elem, out Win32Native.RECT rc) < 0 || rc.Width <= 0 || rc.Height <= 0)
                        continue;

                    string name = ReadCachedBstr(elem, 55);
                    string autoId = ReadCachedBstr(elem, 61);
                    string cls = ReadCachedBstr(elem, 62);

                    candidates.Add(new Win32TaskbarButtonCandidate(
                        name,
                        autoId,
                        cls,
                        ctrlType,
                        isOffscreen,
                        new MacRect(rc.Left, rc.Top, rc.Width, rc.Height)));
                }
                finally
                {
                    ReleaseCom(ref elem);
                }
            }

            return Win32TaskbarButtonMatcher.TrySelectBestButton(
                candidates,
                windowTitle,
                processName,
                executableFileName,
                trayRect,
                out buttonRect);
        }
        finally
        {
            ReleaseCom(ref elemArray);
            ReleaseCom(ref trayElem);
        }
    }

    private static List<(IntPtr TrayHwnd, MacRect TrayRect, MacDockEdge TrayEdge)> CollectOrderedTaskbarWindows(
        MacRect windowMonitorRect,
        MacDockEdge fallbackEdge)
    {
        var primaryMatch = new List<(IntPtr, MacRect, MacDockEdge)>(2);
        var secondary = new List<(IntPtr, MacRect, MacDockEdge)>(4);

        void ConsiderTray(IntPtr trayHwnd)
        {
            if (trayHwnd == IntPtr.Zero || !Win32Native.IsWindowVisible(trayHwnd))
                return;

            if (!Win32Native.GetWindowRect(trayHwnd, out Win32Native.RECT rc) || rc.Width <= 0 || rc.Height <= 0)
                return;

            var trayRect = new MacRect(rc.Left, rc.Top, rc.Width, rc.Height);
            MacRect trayMonitor = QueryMonitorForRect(rc, windowMonitorRect);
            MacDockEdge trayEdge = Win32GenieMathHelper.InferDockEdgeFromTaskbarRect(trayRect, trayMonitor, fallbackEdge);

            bool onWindowMonitor =
                windowMonitorRect.Width > 0f &&
                windowMonitorRect.Height > 0f &&
                trayRect.Right > windowMonitorRect.Left &&
                trayRect.Left < windowMonitorRect.Right &&
                trayRect.Bottom > windowMonitorRect.Top &&
                trayRect.Top < windowMonitorRect.Bottom;

            if (onWindowMonitor)
                primaryMatch.Add((trayHwnd, trayRect, trayEdge));
            else
                secondary.Add((trayHwnd, trayRect, trayEdge));
        }

        // Check secondary monitor taskbars first, plus primary Shell_TrayWnd.
        IntPtr sec = IntPtr.Zero;
        for (int guard = 0; guard < 16; guard++)
        {
            sec = Win32Native.FindWindowExW(IntPtr.Zero, sec, "Shell_SecondaryTrayWnd", null);
            if (sec == IntPtr.Zero)
                break;
            ConsiderTray(sec);
        }

        IntPtr primaryTray = Win32Native.FindWindowW("Shell_TrayWnd", null);
        ConsiderTray(primaryTray);

        primaryMatch.AddRange(secondary);
        return primaryMatch;
    }

    private static MacRect QueryMonitorForRect(Win32Native.RECT rc, MacRect fallbackMonitor)
    {
        try
        {
            Win32Native.RECT copy = rc;
            IntPtr hMon = Win32Native.MonitorFromRect(ref copy, Win32Native.MONITOR_DEFAULTTONEAREST);
            if (hMon != IntPtr.Zero)
            {
                var info = new Win32Native.MONITORINFO
                {
                    cbSize = GetMonitorInfoStructSize()
                };
                if (Win32Native.GetMonitorInfoW(hMon, ref info) &&
                    info.rcMonitor.Width > 0 &&
                    info.rcMonitor.Height > 0)
                {
                    return new MacRect(
                        info.rcMonitor.Left,
                        info.rcMonitor.Top,
                        info.rcMonitor.Width,
                        info.rcMonitor.Height);
                }
            }
        }
        catch
        {
            // Fall back cleanly.
        }

        return fallbackMonitor;
    }

    private static string ReadWindowTitle(IntPtr hwnd)
    {
        try
        {
            int len = Win32Native.GetWindowTextLengthW(hwnd);
            if (len <= 0)
                return string.Empty;

            int safeLen = Math.Min(len, 512);
            var buf = new char[safeLen + 1];
            int copied = Win32Native.GetWindowTextW(hwnd, buf, buf.Length);
            return copied > 0 ? new string(buf, 0, copied) : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }

    private static void GetProcessIdentifiers(out string processName, out string executableFileName)
    {
        processName = string.Empty;
        executableFileName = string.Empty;

        try
        {
            using Process proc = Process.GetCurrentProcess();
            processName = proc.ProcessName ?? string.Empty;
            try
            {
#if NET8_0_OR_GREATER
                string? fullPath = Environment.ProcessPath;
#else
                string? fullPath = proc.MainModule?.FileName;
#endif
                if (!string.IsNullOrEmpty(fullPath))
                    executableFileName = Path.GetFileName(fullPath);
            }
            catch
            {
                // MainModule can throw in restricted security contexts; fall back to processName.exe.
            }

            if (string.IsNullOrEmpty(executableFileName) && !string.IsNullOrEmpty(processName))
                executableFileName = processName + ".exe";
        }
        catch
        {
            // Ignore process inspection errors.
        }
    }

    private static string ReadCachedBstr(IntPtr elem, int slot)
    {
        if (ElemGetCachedBstr(elem, slot, out IntPtr bstr) < 0 || bstr == IntPtr.Zero)
            return string.Empty;

        try
        {
            return Marshal.PtrToStringBSTR(bstr) ?? string.Empty;
        }
        finally
        {
            Marshal.FreeBSTR(bstr);
        }
    }

    private static unsafe uint GetMonitorInfoStructSize() => (uint)sizeof(Win32Native.MONITORINFO);

#if NET8_0_OR_GREATER
    private static unsafe IntPtr GetVtableSlot(IntPtr comPtr, int slotIndex)
    {
        if (comPtr == IntPtr.Zero)
            return IntPtr.Zero;

        IntPtr* vtable = *(IntPtr**)comPtr;
        return vtable != null ? vtable[slotIndex] : IntPtr.Zero;
    }

    private static unsafe int UiaElementFromHandle(IntPtr uia, IntPtr hwnd, out IntPtr element)
    {
        IntPtr result = IntPtr.Zero;
        IntPtr fn = GetVtableSlot(uia, 6);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)fn)(uia, hwnd, &result)
            : Win32Native.E_POINTER;
        element = result;
        return hr;
    }

    private static unsafe int UiaGetControlViewCondition(IntPtr uia, out IntPtr condition)
    {
        IntPtr result = IntPtr.Zero;
        IntPtr fn = GetVtableSlot(uia, 18);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)fn)(uia, &result)
            : Win32Native.E_POINTER;
        condition = result;
        return hr;
    }

    private static unsafe int UiaCreateCacheRequest(IntPtr uia, out IntPtr cacheRequest)
    {
        IntPtr result = IntPtr.Zero;
        IntPtr fn = GetVtableSlot(uia, 20);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)fn)(uia, &result)
            : Win32Native.E_POINTER;
        cacheRequest = result;
        return hr;
    }

    private static unsafe int CacheReqAddProperty(IntPtr cacheReq, int propertyId)
    {
        IntPtr fn = GetVtableSlot(cacheReq, 3);
        return fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)fn)(cacheReq, propertyId)
            : Win32Native.E_POINTER;
    }

    private static unsafe int CacheReqPutAutomationElementMode(IntPtr cacheReq, int mode)
    {
        IntPtr fn = GetVtableSlot(cacheReq, 11);
        return fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)fn)(cacheReq, mode)
            : Win32Native.E_POINTER;
    }

    private static unsafe int ElemFindAllBuildCache(
        IntPtr elem,
        int scope,
        IntPtr condition,
        IntPtr cacheRequest,
        out IntPtr foundArray)
    {
        IntPtr result = IntPtr.Zero;
        IntPtr fn = GetVtableSlot(elem, 8);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, IntPtr, IntPtr*, int>)fn)(elem, scope, condition, cacheRequest, &result)
            : Win32Native.E_POINTER;
        foundArray = result;
        return hr;
    }

    private static unsafe int ArrayGetLength(IntPtr elemArray, out int length)
    {
        int value = 0;
        IntPtr fn = GetVtableSlot(elemArray, 3);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)fn)(elemArray, &value)
            : Win32Native.E_POINTER;
        length = value;
        return hr;
    }

    private static unsafe int ArrayGetElement(IntPtr elemArray, int index, out IntPtr element)
    {
        IntPtr result = IntPtr.Zero;
        IntPtr fn = GetVtableSlot(elemArray, 4);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int>)fn)(elemArray, index, &result)
            : Win32Native.E_POINTER;
        element = result;
        return hr;
    }

    private static unsafe int ElemGetCachedInt(IntPtr elem, int slot, out int value)
    {
        int result = 0;
        IntPtr fn = GetVtableSlot(elem, slot);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)fn)(elem, &result)
            : Win32Native.E_POINTER;
        value = result;
        return hr;
    }

    private static unsafe int ElemGetCachedBstr(IntPtr elem, int slot, out IntPtr bstr)
    {
        IntPtr result = IntPtr.Zero;
        IntPtr fn = GetVtableSlot(elem, slot);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)fn)(elem, &result)
            : Win32Native.E_POINTER;
        bstr = result;
        return hr;
    }

    private static unsafe int ElemGetCachedRect(IntPtr elem, out Win32Native.RECT rect)
    {
        Win32Native.RECT result = default;
        IntPtr fn = GetVtableSlot(elem, 75);
        int hr = fn != IntPtr.Zero
            ? ((delegate* unmanaged[Stdcall]<IntPtr, Win32Native.RECT*, int>)fn)(elem, &result)
            : Win32Native.E_POINTER;
        rect = result;
        return hr;
    }

    private static unsafe void ReleaseCom(ref IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return;

        IntPtr toRelease = ptr;
        ptr = IntPtr.Zero;
        try
        {
            IntPtr fn = GetVtableSlot(toRelease, 2);
            if (fn != IntPtr.Zero)
                ((delegate* unmanaged[Stdcall]<IntPtr, uint>)fn)(toRelease);
        }
        catch
        {
            // Ignore COM teardown failures.
        }
    }
#else
    private static int UiaElementFromHandle(IntPtr uia, IntPtr hwnd, out IntPtr element) =>
        GetVtableDelegate<UiaElementFromHandleDelegate>(uia, 6)(uia, hwnd, out element);

    private static int UiaGetControlViewCondition(IntPtr uia, out IntPtr condition) =>
        GetVtableDelegate<UiaGetControlViewConditionDelegate>(uia, 18)(uia, out condition);

    private static int UiaCreateCacheRequest(IntPtr uia, out IntPtr cacheRequest) =>
        GetVtableDelegate<UiaCreateCacheRequestDelegate>(uia, 20)(uia, out cacheRequest);

    private static int CacheReqAddProperty(IntPtr cacheReq, int propertyId) =>
        GetVtableDelegate<CacheReqAddPropertyDelegate>(cacheReq, 3)(cacheReq, propertyId);

    private static int CacheReqPutAutomationElementMode(IntPtr cacheReq, int mode) =>
        GetVtableDelegate<CacheReqPutAutomationElementModeDelegate>(cacheReq, 11)(cacheReq, mode);

    private static int ElemFindAllBuildCache(
        IntPtr elem,
        int scope,
        IntPtr condition,
        IntPtr cacheRequest,
        out IntPtr foundArray) =>
        GetVtableDelegate<ElemFindAllBuildCacheDelegate>(elem, 8)(elem, scope, condition, cacheRequest, out foundArray);

    private static int ArrayGetLength(IntPtr elemArray, out int length) =>
        GetVtableDelegate<ArrayGetLengthDelegate>(elemArray, 3)(elemArray, out length);

    private static int ArrayGetElement(IntPtr elemArray, int index, out IntPtr element) =>
        GetVtableDelegate<ArrayGetElementDelegate>(elemArray, 4)(elemArray, index, out element);

    private static int ElemGetCachedInt(IntPtr elem, int slot, out int value) =>
        GetVtableDelegate<ElemGetCachedIntDelegate>(elem, slot)(elem, out value);

    private static int ElemGetCachedBstr(IntPtr elem, int slot, out IntPtr bstr) =>
        GetVtableDelegate<ElemGetCachedBstrDelegate>(elem, slot)(elem, out bstr);

    private static int ElemGetCachedRect(IntPtr elem, out Win32Native.RECT rect) =>
        GetVtableDelegate<ElemGetCachedRectDelegate>(elem, 75)(elem, out rect);

    private static TDelegate GetVtableDelegate<TDelegate>(IntPtr comPtr, int slotIndex) where TDelegate : Delegate
    {
        IntPtr vtable = Marshal.ReadIntPtr(comPtr);
        IntPtr methodPtr = Marshal.ReadIntPtr(vtable, slotIndex * IntPtr.Size);
        return Marshal.GetDelegateForFunctionPointer<TDelegate>(methodPtr);
    }

    private static void ReleaseCom(ref IntPtr ptr)
    {
        if (ptr == IntPtr.Zero)
            return;

        IntPtr toRelease = ptr;
        ptr = IntPtr.Zero;
        try
        {
            var release = GetVtableDelegate<ComReleaseDelegate>(toRelease, 2);
            release(toRelease);
        }
        catch
        {
            // Ignore COM teardown failures.
        }
    }
#endif
}
