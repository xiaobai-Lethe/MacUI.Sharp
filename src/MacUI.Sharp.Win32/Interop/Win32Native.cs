using System.ComponentModel;
using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Win32;

/// <summary>
/// Low-level Win32 P/Invoke declarations, native constants, interop structures, and platform helpers for
/// <c>user32.dll</c>, <c>gdi32.dll</c>, <c>dwmapi.dll</c>, <c>opengl32.dll</c>, <c>kernel32.dll</c>,
/// <c>imm32.dll</c>, <c>shell32.dll</c>, <c>comdlg32.dll</c>, <c>ole32.dll</c>, <c>advapi32.dll</c>,
/// <c>shcore.dll</c>, <c>uiautomationcore.dll</c>, and <c>winmm.dll</c>.
/// Compatible with .NET Framework 4.8 and .NET 8–11 on x86, x64, and ARM64.
/// </summary>
/// <remarks>
/// This static type is part of MacUI.Sharp's internal Win32 platform infrastructure and is hidden from
/// standard IntelliSense completion via <see cref="EditorBrowsableState.Never"/>.
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class Win32Native
{
    public const string User32 = "user32.dll";
    public const string Gdi32 = "gdi32.dll";
    public const string DwmApi = "dwmapi.dll";
    public const string OpenGl32 = "opengl32.dll";
    public const string Kernel32 = "kernel32.dll";
    public const string Imm32 = "imm32.dll";
    public const string Shell32 = "shell32.dll";
    public const string ComDlg32 = "comdlg32.dll";
    public const string Ole32 = "ole32.dll";
    public const string Advapi32 = "advapi32.dll";
    public const string Shcore = "shcore.dll";
    public const string UiAutomationCore = "uiautomationcore.dll";
    public const string WinMm = "winmm.dll";

    // Special HWND constants
    public static readonly IntPtr HWND_TOP = IntPtr.Zero;
    public static readonly IntPtr HWND_BOTTOM = new(1);
    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);
    public static readonly IntPtr HWND_MESSAGE = new(-3);

    // Window Styles
    public const uint WS_OVERLAPPED = 0x00000000;
    public const uint WS_POPUP = 0x80000000;
    public const uint WS_CHILD = 0x40000000;
    public const uint WS_VISIBLE = 0x10000000;
    public const uint WS_CLIPSIBLINGS = 0x04000000;
    public const uint WS_CLIPCHILDREN = 0x02000000;
    public const uint WS_MAXIMIZE = 0x01000000;
    public const uint WS_CAPTION = 0x00C00000;
    public const uint WS_BORDER = 0x00800000;
    public const uint WS_SYSMENU = 0x00080000;
    public const uint WS_THICKFRAME = 0x00040000;
    public const uint WS_MINIMIZEBOX = 0x00020000;
    public const uint WS_MAXIMIZEBOX = 0x00010000;
    public const uint WS_OVERLAPPEDWINDOW = WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX;

    public const uint WS_EX_TOPMOST = 0x00000008;
    public const uint WS_EX_TRANSPARENT = 0x00000020;
    public const uint WS_EX_TOOLWINDOW = 0x00000080;
    public const uint WS_EX_APPWINDOW = 0x00040000;
    public const uint WS_EX_LAYERED = 0x00080000;
    public const uint WS_EX_NOREDIRECTIONBITMAP = 0x00200000;
    public const uint WS_EX_NOACTIVATE = 0x08000000;

    // Class Styles
    public const uint CS_VREDRAW = 0x0001;
    public const uint CS_HREDRAW = 0x0002;
    public const uint CS_DBLCLKS = 0x0008;
    public const uint CS_OWNDC = 0x0020;

    // ShowWindow Commands
    public const int SW_HIDE = 0;
    public const int SW_SHOWNORMAL = 1;
    public const int SW_SHOWMINIMIZED = 2;
    public const int SW_SHOWMAXIMIZED = 3;
    public const int SW_SHOWNOACTIVATE = 4;
    public const int SW_SHOW = 5;
    public const int SW_MINIMIZE = 6;
    public const int SW_SHOWMINNOACTIVE = 7;
    public const int SW_RESTORE = 9;

    // Window Messages
    public const uint WM_CREATE = 0x0001;
    public const uint WM_DESTROY = 0x0002;
    public const uint WM_MOVE = 0x0003;
    public const uint WM_SIZE = 0x0005;
    public const uint WM_ACTIVATE = 0x0006;
    public const uint WM_SETFOCUS = 0x0007;
    public const uint WM_KILLFOCUS = 0x0008;
    public const uint WM_PAINT = 0x000F;
    public const uint WM_CLOSE = 0x0010;
    public const uint WM_QUIT = 0x0012;
    public const uint WM_ERASEBKGND = 0x0014;
    public const uint WM_SETTINGCHANGE = 0x001A;
    public const uint WM_ACTIVATEAPP = 0x001C;
    public const uint WM_CANCELMODE = 0x001F;
    public const uint WM_SETCURSOR = 0x0020;
    public const uint WM_MOUSEACTIVATE = 0x0021;
    public const uint WM_GETMINMAXINFO = 0x0024;
    public const uint WM_GETOBJECT = 0x003D;
    public const uint WM_WINDOWPOSCHANGED = 0x0047;
    public const uint WM_CONTEXTMENU = 0x007B;
    public const uint WM_DISPLAYCHANGE = 0x007E;
    public const uint WM_SETICON = 0x0080;
    public const uint WM_NCDESTROY = 0x0082;
    public const uint WM_NCCALCSIZE = 0x0083;
    public const uint WM_NCHITTEST = 0x0084;
    public const uint WM_NCACTIVATE = 0x0086;
    public const uint WM_NCMOUSEMOVE = 0x00A0;
    public const uint WM_NCLBUTTONDOWN = 0x00A1;
    public const uint WM_NCLBUTTONUP = 0x00A2;
    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_KEYUP = 0x0101;
    public const uint WM_CHAR = 0x0102;
    public const uint WM_SYSKEYDOWN = 0x0104;
    public const uint WM_SYSKEYUP = 0x0105;
    public const uint WM_IME_STARTCOMPOSITION = 0x010D;
    public const uint WM_IME_ENDCOMPOSITION = 0x010E;
    public const uint WM_IME_COMPOSITION = 0x010F;
    public const uint WM_SYSCOMMAND = 0x0112;
    public const uint WM_MOUSEMOVE = 0x0200;
    public const uint WM_LBUTTONDOWN = 0x0201;
    public const uint WM_LBUTTONUP = 0x0202;
    public const uint WM_LBUTTONDBLCLK = 0x0203;
    public const uint WM_RBUTTONDOWN = 0x0204;
    public const uint WM_RBUTTONUP = 0x0205;
    public const uint WM_RBUTTONDBLCLK = 0x0206;
    public const uint WM_MBUTTONDOWN = 0x0207;
    public const uint WM_MBUTTONUP = 0x0208;
    public const uint WM_MBUTTONDBLCLK = 0x0209;
    public const uint WM_MOUSEWHEEL = 0x020A;
    public const uint WM_MOUSEHWHEEL = 0x020E;
    public const uint WM_CAPTURECHANGED = 0x0215;
    public const uint WM_ENTERSIZEMOVE = 0x0231;
    public const uint WM_EXITSIZEMOVE = 0x0232;
    public const uint WM_DROPFILES = 0x0233;
    public const uint WM_IME_SETCONTEXT = 0x0281;
    public const uint WM_IME_NOTIFY = 0x0282;
    public const uint WM_IME_REQUEST = 0x0288;
    public const uint WM_NCMOUSELEAVE = 0x02A2;
    public const uint WM_MOUSELEAVE = 0x02A3;
    public const uint WM_DPICHANGED = 0x02E0;
    public const uint WM_APP = 0x8000;
    public const uint WM_MACUI_WAKE = WM_APP + 0x42;
    public const uint WM_MACUI_TRAY = WM_APP + 0x43;

    // WM_SIZE wParam values
    public const int SIZE_RESTORED = 0;
    public const int SIZE_MINIMIZED = 1;
    public const int SIZE_MAXIMIZED = 2;

    // WM_NCHITTEST codes
    public const int HTTRANSPARENT = -1;
    public const int HTCLIENT = 1;
    public const int HTCAPTION = 2;
    public const int HTMAXBUTTON = 9;
    public const int HTLEFT = 10;
    public const int HTRIGHT = 11;
    public const int HTTOP = 12;
    public const int HTTOPLEFT = 13;
    public const int HTTOPRIGHT = 14;
    public const int HTBOTTOM = 15;
    public const int HTBOTTOMLEFT = 16;
    public const int HTBOTTOMRIGHT = 17;

    // WM_MOUSEACTIVATE return codes
    public const int MA_NOACTIVATE = 3;
    public const int MA_NOACTIVATEANDEAT = 4;

    // SetWindowPos flags
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_HIDEWINDOW = 0x0080;

    // PeekMessage flags
    public const uint PM_REMOVE = 0x0001;

    // TrackMouseEvent flags
    public const uint TME_LEAVE = 0x00000002;
    public const uint TME_NONCLIENT = 0x00000010;

    // SystemParametersInfo actions & High Contrast flags
    public const uint SPI_GETHIGHCONTRAST = 0x0042;
    public const uint SPI_GETWHEELSCROLLLINES = 0x0068;
    public const uint SPI_GETWHEELSCROLLCHARS = 0x006C;
    public const uint HCF_HIGHCONTRASTON = 0x00000001;

    // FlashWindowEx flags (User Attention)
    public const uint FLASHW_STOP = 0;
    public const uint FLASHW_CAPTION = 1;
    public const uint FLASHW_TRAY = 2;
    public const uint FLASHW_ALL = 3;
    public const uint FLASHW_TIMER = 4;
    public const uint FLASHW_TIMERNOFG = 12;

    // SystemMetrics / Monitor
    public const int SM_CXSCREEN = 0;
    public const int SM_CYSCREEN = 1;
    public const int SM_CXICON = 11;
    public const int SM_CYICON = 12;
    public const int SM_CXSIZEFRAME = 32;
    public const int SM_CYSIZEFRAME = 33;
    public const int SM_CXDOUBLECLK = 36;
    public const int SM_CYDOUBLECLK = 37;
    public const int SM_CXSMICON = 49;
    public const int SM_CYSMICON = 50;
    public const int SM_CXPADDEDBORDER = 92;
    public const uint MONITOR_DEFAULTTONEAREST = 2;
    public const uint MONITORINFOF_PRIMARY = 0x00000001;
    public const int MDT_EFFECTIVE_DPI = 0;

    // GetWindowLong / SetWindowLong indices
    public const int GWL_STYLE = -16;
    public const int GWL_EXSTYLE = -20;

    // WM_SETICON wParam values
    public const int ICON_SMALL = 0;
    public const int ICON_BIG = 1;

    // Display Settings
    public const int ENUM_CURRENT_SETTINGS = -1;
    public const uint DM_DISPLAYFREQUENCY = 0x00400000;

    // Clipboard & Global Memory
    public const uint CF_TEXT = 1;
    public const uint CF_UNICODETEXT = 13;
    public const uint CF_HDROP = 15;
    public const uint GMEM_MOVEABLE = 0x0002;
    public const uint GMEM_ZEROINIT = 0x0040;

    // DPI Awareness Context
    public static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new(-4);
    public const int LOGPIXELSX = 88;

    // WM_SYSCOMMAND codes
    public const int SC_MINIMIZE = 0xF020;
    public const int SC_RESTORE = 0xF120;

    // DWM Attributes
    public const int DWMWA_TRANSITIONS_FORCEDISABLED = 3;
    public const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    public const int DWMWA_CLOAK = 13;
    public const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    public const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    public const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    public const int DWMWCP_DONOTROUND = 1;
    public const int DWMWCP_ROUND = 2;

    // DWM System Backdrop Types (Windows 11 22H2+)
    public const int DWMSBT_AUTO = 0;
    public const int DWMSBT_NONE = 1;
    public const int DWMSBT_MAINWINDOW = 2;
    public const int DWMSBT_TRANSIENTWINDOW = 3;
    public const int DWMSBT_TABBEDWINDOW = 4;

    // Taskbar Progress (ITaskbarList3 TBPFLAG) & COM constants
    public const uint TBPF_NOPROGRESS = 0x00000000;
    public const uint TBPF_INDETERMINATE = 0x00000001;
    public const uint TBPF_NORMAL = 0x00000002;
    public const uint TBPF_ERROR = 0x00000004;
    public const uint TBPF_PAUSED = 0x00000008;
    public const uint CLSCTX_INPROC_SERVER = 0x00000001;
    public const uint COINIT_APARTMENTTHREADED = 0x00000002;

    // Common File Dialog (comdlg32) flags
    public const uint OFN_OVERWRITEPROMPT = 0x00000002;
    public const uint OFN_HIDEREADONLY = 0x00000004;
    public const uint OFN_NOCHANGEDIR = 0x00000008;
    public const uint OFN_ALLOWMULTISELECT = 0x00000200;
    public const uint OFN_PATHMUSTEXIST = 0x00000800;
    public const uint OFN_FILEMUSTEXIST = 0x00001000;
    public const uint OFN_EXPLORER = 0x00080000;

    // Folder Picker (SHBrowseForFolderW) flags & messages
    public const uint BIF_RETURNONLYFSDIRS = 0x00000001;
    public const uint BIF_EDITBOX = 0x00000010;
    public const uint BIF_NEWDIALOGSTYLE = 0x00000040;
    public const uint BIF_USENEWUI = BIF_NEWDIALOGSTYLE | BIF_EDITBOX;
    public const uint BFFM_INITIALIZED = 1;
    public const uint BFFM_SETSELECTIONW = 0x0467;

    // Registry & Wait constants (advapi32 / kernel32)
    public static readonly IntPtr HKEY_CURRENT_USER = new(unchecked((int)0x80000001));
    public const uint KEY_READ = 0x00020019;
    public const uint KEY_NOTIFY = 0x00000010;
    public const uint RRF_RT_REG_DWORD = 0x00000010;
    public const uint REG_NOTIFY_CHANGE_LAST_SET = 0x00000004;
    public const int ERROR_SUCCESS = 0;
    public const int ERROR_CLASS_ALREADY_EXISTS = 1410;
    public const uint WAIT_OBJECT_0 = 0x00000000;
    public const uint INFINITE = 0xFFFFFFFF;

    // Layered Window & Per-Pixel Alpha Blending Constants
    public const uint LWA_COLORKEY = 0x00000001;
    public const uint LWA_ALPHA = 0x00000002;
    public const uint ULW_ALPHA = 0x00000002;
    public const byte AC_SRC_OVER = 0x00;
    public const byte AC_SRC_ALPHA = 0x01;

    // AppBar / Taskbar Constants (shell32)
    public const uint ABM_GETSTATE = 0x00000004;
    public const uint ABM_GETTASKBARPOS = 0x00000005;
    public const uint ABS_AUTOHIDE = 0x00000001;
    public const uint ABE_LEFT = 0;
    public const uint ABE_TOP = 1;
    public const uint ABE_RIGHT = 2;
    public const uint ABE_BOTTOM = 3;

    // Standard Cursors & Icons
    public const int IDC_ARROW = 32512;
    public const int IDC_IBEAM = 32513;
    public const int IDC_SIZENWSE = 32642;
    public const int IDC_SIZENESW = 32643;
    public const int IDC_SIZEWE = 32644;
    public const int IDC_SIZENS = 32645;
    public const int IDC_HAND = 32649;
    public const int IDI_APPLICATION = 32512;

    // IME Composition & Candidate Constants (imm32)
    public const uint GCS_COMPSTR = 0x0008;
    public const uint GCS_COMPATTR = 0x0010;
    public const uint GCS_COMPCLAUSE = 0x0020;
    public const uint GCS_CURSORPOS = 0x0080;
    public const uint GCS_RESULTSTR = 0x0800;

    // IME Composition String Attribute values (GCS_COMPATTR)
    public const byte ATTR_INPUT = 0x00;
    public const byte ATTR_TARGET_CONVERTED = 0x01;
    public const byte ATTR_CONVERTED = 0x02;
    public const byte ATTR_TARGET_NOTCONVERTED = 0x03;
    public const byte ATTR_INPUT_ERROR = 0x04;

    // WM_IME_REQUEST wParam command codes (imm.h)
    public const int IMR_COMPOSITIONWINDOW = 0x0001;
    public const int IMR_CANDIDATEWINDOW = 0x0002;
    public const int IMR_COMPOSITIONFONT = 0x0003;
    public const int IMR_RECONVERTSTRING = 0x0004;
    public const int IMR_CONFIRMRECONVERTSTRING = 0x0005;
    public const int IMR_QUERYCHARPOSITION = 0x0006;
    public const int IMR_DOCUMENTFEED = 0x0007;

    public const uint CFS_DEFAULT = 0x0000;
    public const uint CFS_RECT = 0x0001;
    public const uint CFS_POINT = 0x0002;
    public const uint CFS_CANDIDATEPOS = 0x0040;
    public const uint CFS_EXCLUDE = 0x0080;

    // WM_IME_NOTIFY wParam command codes (imm.h)
    public const int IMN_CLOSESTATUSWINDOW = 0x0001;
    public const int IMN_OPENSTATUSWINDOW = 0x0002;
    public const int IMN_CHANGECANDIDATE = 0x0003;
    public const int IMN_CLOSECANDIDATE = 0x0004;
    public const int IMN_OPENCANDIDATE = 0x0005;
    public const int IMN_SETCONVERSIONMODE = 0x0006;
    public const int IMN_SETSENTENCEMODE = 0x0007;
    public const int IMN_SETOPENSTATUS = 0x0008;
    public const int IMN_SETCANDIDATEPOS = 0x0009;
    public const int IMN_SETCOMPOSITIONFONT = 0x000A;
    public const int IMN_SETCOMPOSITIONWINDOW = 0x000B;

    public const long ISC_SHOWUICANDIDATEWINDOW = 0x00000001L;
    public const long ISC_SHOWUIALLCANDIDATEWINDOW = 0x0000000FL;
    public const long ISC_SHOWUIGUIDELINE = 0x40000000L;
    public const long ISC_SHOWUICOMPOSITIONWINDOW = 0x80000000L;
    public const long ISC_SHOWUIALL = 0xC000000FL;

    // ImmNotifyIME action / index constants (imm.h)
    public const uint NI_COMPOSITIONSTR = 0x0015;
    public const uint CPS_COMPLETE = 0x0001;
    public const uint CPS_CONVERT = 0x0002;
    public const uint CPS_REVERT = 0x0003;
    public const uint CPS_CANCEL = 0x0004;

    // System Tray (Shell_NotifyIconW) & Popup Menu Constants
    public const uint NIM_ADD = 0x00000000;
    public const uint NIM_MODIFY = 0x00000001;
    public const uint NIM_DELETE = 0x00000002;
    public const uint NIM_SETVERSION = 0x00000004;

    public const uint NOTIFYICON_VERSION_4 = 4;
    public const uint NIN_SELECT = 0x0400;
    public const uint NIN_KEYSELECT = 0x0401;

    public const uint NIF_MESSAGE = 0x00000001;
    public const uint NIF_ICON = 0x00000002;
    public const uint NIF_TIP = 0x00000004;
    public const uint NIF_INFO = 0x00000010;

    public const uint NIIF_NONE = 0x00000000;
    public const uint NIIF_INFO = 0x00000001;

    public const uint MF_STRING = 0x00000000;
    public const uint MF_GRAYED = 0x00000001;
    public const uint MF_DISABLED = 0x00000002;
    public const uint MF_CHECKED = 0x00000008;
    public const uint MF_SEPARATOR = 0x00000800;

    public const uint TPM_LEFTALIGN = 0x0000;
    public const uint TPM_RIGHTBUTTON = 0x0002;
    public const uint TPM_BOTTOMALIGN = 0x0020;
    public const uint TPM_NONOTIFY = 0x0080;
    public const uint TPM_RETURNCMD = 0x0100;

    // GDI DIB constants
    public const uint BI_RGB = 0;
    public const uint DIB_RGB_COLORS = 0;
    public const uint SRCCOPY = 0x00CC0020;

    // Pixel Format Descriptor flags
    public const uint PFD_DOUBLEBUFFER = 0x00000001;
    public const uint PFD_DRAW_TO_WINDOW = 0x00000004;
    public const uint PFD_SUPPORT_OPENGL = 0x00000020;
    public const byte PFD_TYPE_RGBA = 0;
    public const byte PFD_MAIN_PLANE = 0;

    // OpenGL / EGL constants
    public const uint GL_VENDOR = 0x1F00;
    public const uint GL_RENDERER = 0x1F01;
    public const uint GL_VERSION = 0x1F02;
    public const int EGL_CONTEXT_LOST = 0x300E;
    public const uint GL_NO_ERROR = 0;
    public const uint GL_GUILTY_CONTEXT_RESET_ARB = 0x8253;
    public const uint GL_INNOCENT_CONTEXT_RESET_ARB = 0x8254;
    public const uint GL_UNKNOWN_CONTEXT_RESET_ARB = 0x8255;

    // Virtual Key Codes
    public const int VK_BACK = 0x08;
    public const int VK_TAB = 0x09;
    public const int VK_RETURN = 0x0D;
    public const int VK_SHIFT = 0x10;
    public const int VK_CONTROL = 0x11;
    public const int VK_MENU = 0x12;
    public const int VK_ESCAPE = 0x1B;
    public const int VK_SPACE = 0x20;
    public const int VK_PRIOR = 0x21;
    public const int VK_NEXT = 0x22;
    public const int VK_END = 0x23;
    public const int VK_HOME = 0x24;
    public const int VK_LEFT = 0x25;
    public const int VK_UP = 0x26;
    public const int VK_RIGHT = 0x27;
    public const int VK_DOWN = 0x28;
    public const int VK_DELETE = 0x2E;
    public const int VK_LWIN = 0x5B;
    public const int VK_RWIN = 0x5C;
    public const int VK_F1 = 0x70;
    public const int VK_F2 = 0x71;
    public const int VK_F3 = 0x72;
    public const int VK_F4 = 0x73;
    public const int VK_F5 = 0x74;
    public const int VK_F6 = 0x75;
    public const int VK_F7 = 0x76;
    public const int VK_F8 = 0x77;
    public const int VK_F9 = 0x78;
    public const int VK_F10 = 0x79;
    public const int VK_F11 = 0x7A;
    public const int VK_F12 = 0x7B;
    public const int VK_OEM_1 = 0xBA;
    public const int VK_OEM_PLUS = 0xBB;
    public const int VK_OEM_COMMA = 0xBC;
    public const int VK_OEM_MINUS = 0xBD;
    public const int VK_OEM_PERIOD = 0xBE;
    public const int VK_OEM_2 = 0xBF;
    public const int VK_OEM_3 = 0xC0;
    public const int VK_OEM_4 = 0xDB;
    public const int VK_OEM_5 = 0xDC;
    public const int VK_OEM_6 = 0xDD;
    public const int VK_OEM_7 = 0xDE;

    public const int WHEEL_DELTA = 120;

    // Mouse button & modifier state flags (WM_MOUSEMOVE / OLE grfKeyState)
    public const int MK_LBUTTON = 0x0001;
    public const int MK_RBUTTON = 0x0002;
    public const int MK_SHIFT = 0x0004;
    public const int MK_CONTROL = 0x0008;
    public const int MK_MBUTTON = 0x0010;
    public const int MK_ALT = 0x0020;

    // OLE Drag & Drop & COM HRESULT / FORMATETC / STGMEDIUM constants
    public const uint DROPEFFECT_NONE = 0x00000000;
    public const uint DROPEFFECT_COPY = 0x00000001;
    public const uint DROPEFFECT_MOVE = 0x00000002;
    public const uint DROPEFFECT_LINK = 0x00000004;
    public const uint DROPEFFECT_SCROLL = 0x80000000;

    public const int S_OK = 0;
    public const int S_FALSE = 1;
    public const int DRAGDROP_S_DROP = 0x00040100;
    public const int DRAGDROP_S_CANCEL = 0x00040101;
    public const int DRAGDROP_S_USEDEFAULTCURSORS = 0x00040102;
    public const int E_NOTIMPL = unchecked((int)0x80004001);
    public const int E_NOINTERFACE = unchecked((int)0x80004002);
    public const int E_POINTER = unchecked((int)0x80004003);
    public const int E_INVALIDARG = unchecked((int)0x80070057);
    public const int E_OUTOFMEMORY = unchecked((int)0x8007000E);
    public const int E_UNEXPECTED = unchecked((int)0x8000FFFF);
    public const int DV_E_FORMATETC = unchecked((int)0x80040064);
    public const int DV_E_LINDEX = unchecked((int)0x80040068);
    public const int DV_E_TYMED = unchecked((int)0x80040069);
    public const int DV_E_DVASPECT = unchecked((int)0x8004006B);
    public const int OLE_E_ADVISENOTSUPPORTED = unchecked((int)0x80040003);
    public const int CO_E_NOTINITIALIZED = unchecked((int)0x800401F0);
    public const int RPC_E_CHANGED_MODE = unchecked((int)0x80010106);

    public const uint DATADIR_GET = 1;
    public const uint DATADIR_SET = 2;
    public const uint DVASPECT_CONTENT = 1;
    public const uint TYMED_NULL = 0;
    public const uint TYMED_HGLOBAL = 1;

    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [EditorBrowsable(EditorBrowsableState.Never)]
    public delegate int BrowseCallbackProc(IntPtr hwnd, uint uMsg, IntPtr lParam, IntPtr lpData);

    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public IntPtr lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct POINT
    {
        public int X;
        public int Y;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct POINTL
    {
        public int X;
        public int Y;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct FORMATETC
    {
        public ushort cfFormat;
        public IntPtr ptd;
        public uint dwAspect;
        public int lindex;
        public uint tymed;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct STGMEDIUM
    {
        public uint tymed;
        public IntPtr unionmember;
        public IntPtr pUnkForRelease;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct DROPFILES
    {
        public uint pFiles;
        public POINT pt;
        public int fNC;
        public int fWide;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct SIZE
    {
        public int cx;
        public int cy;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct BLENDFUNCTION
    {
        public byte BlendOp;
        public byte BlendFlags;
        public byte SourceConstantAlpha;
        public byte AlphaFormat;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;

        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct APPBARDATA
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage;
        public uint uEdge;
        public RECT rc;
        public IntPtr lParam;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public POINT pt;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct PAINTSTRUCT
    {
        public IntPtr hdc;
        public int fErase;
        public RECT rcPaint;
        public int fRestore;
        public int fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
        public byte[] rgbReserved;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS
    {
        public IntPtr hwnd;
        public IntPtr hwndInsertAfter;
        public int x;
        public int y;
        public int cx;
        public int cy;
        public uint flags;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct NCCALCSIZE_PARAMS
    {
        public RECT rgrc0;
        public RECT rgrc1;
        public RECT rgrc2;
        public IntPtr lppos;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct MONITORINFO
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct MONITORINFOEXW
    {
        public uint cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string? szDevice;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct TRACKMOUSEEVENT
    {
        public uint cbSize;
        public uint dwFlags;
        public IntPtr hwndTrack;
        public uint dwHoverTime;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct MARGINS
    {
        public int cxLeftWidth;
        public int cxRightWidth;
        public int cyTopHeight;
        public int cyBottomHeight;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFOHEADER
    {
        public uint biSize;
        public int biWidth;
        public int biHeight;
        public ushort biPlanes;
        public ushort biBitCount;
        public uint biCompression;
        public uint biSizeImage;
        public int biXPelsPerMeter;
        public int biYPelsPerMeter;
        public uint biClrUsed;
        public uint biClrImportant;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct BITMAPINFO
    {
        public BITMAPINFOHEADER bmiHeader;
        public uint bmiColors;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct PIXELFORMATDESCRIPTOR
    {
        public ushort nSize;
        public ushort nVersion;
        public uint dwFlags;
        public byte iPixelType;
        public byte cColorBits;
        public byte cRedBits;
        public byte cRedShift;
        public byte cGreenBits;
        public byte cGreenShift;
        public byte cBlueBits;
        public byte cBlueShift;
        public byte cAlphaBits;
        public byte cAlphaShift;
        public byte cAccumBits;
        public byte cAccumRedBits;
        public byte cAccumGreenBits;
        public byte cAccumBlueBits;
        public byte cAccumAlphaBits;
        public byte cDepthBits;
        public byte cStencilBits;
        public byte cAuxBuffers;
        public byte iLayerType;
        public byte bReserved;
        public uint dwLayerMask;
        public uint dwVisibleMask;
        public uint dwDamageMask;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODEW
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string? dmDeviceName;
        public ushort dmSpecVersion;
        public ushort dmDriverVersion;
        public ushort dmSize;
        public ushort dmDriverExtra;
        public uint dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public uint dmDisplayOrientation;
        public uint dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string? dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel;
        public uint dmPelsWidth;
        public uint dmPelsHeight;
        public uint dmDisplayFlags;
        public uint dmDisplayFrequency;
        public uint dmICMMethod;
        public uint dmICMIntent;
        public uint dmMediaType;
        public uint dmDitherType;
        public uint dmReserved1;
        public uint dmReserved2;
        public uint dmPanningWidth;
        public uint dmPanningHeight;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct COMPOSITIONFORM
    {
        public uint dwStyle;
        public POINT ptCurrentPos;
        public RECT rcArea;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct CANDIDATEFORM
    {
        public uint dwIndex;
        public uint dwStyle;
        public POINT ptCurrentPos;
        public RECT rcArea;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct IMECHARPOSITION
    {
        public uint dwSize;
        public uint dwCharPos;
        public POINT pt;
        public uint cLineHeight;
        public RECT rcDocument;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct LOGFONTW
    {
        public int lfHeight;
        public int lfWidth;
        public int lfEscapement;
        public int lfOrientation;
        public int lfWeight;
        public byte lfItalic;
        public byte lfUnderline;
        public byte lfStrikeOut;
        public byte lfCharSet;
        public byte lfOutPrecision;
        public byte lfClipPrecision;
        public byte lfQuality;
        public byte lfPitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string? lfFaceName;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct HIGHCONTRASTW
    {
        public uint cbSize;
        public uint dwFlags;
        public IntPtr lpszDefaultScheme;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public uint dwState;
        public uint dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public uint uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct ICONINFO
    {
        [MarshalAs(UnmanagedType.Bool)]
        public bool fIcon;
        public uint xHotspot;
        public uint yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct OPENFILENAMEW
    {
        public uint lStructSize;
        public IntPtr hwndOwner;
        public IntPtr hInstance;
        public IntPtr lpstrFilter;
        public IntPtr lpstrCustomFilter;
        public uint nMaxCustFilter;
        public uint nFilterIndex;
        public IntPtr lpstrFile;
        public uint nMaxFile;
        public IntPtr lpstrFileTitle;
        public uint nMaxFileTitle;
        public IntPtr lpstrInitialDir;
        public IntPtr lpstrTitle;
        public uint Flags;
        public ushort nFileOffset;
        public ushort nFileExtension;
        public IntPtr lpstrDefExt;
        public IntPtr lCustData;
        public IntPtr lpfnHook;
        public IntPtr lpTemplateName;
        public IntPtr pvReserved;
        public uint dwReserved;
        public uint FlagsEx;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct BROWSEINFOW
    {
        public IntPtr hwndOwner;
        public IntPtr pidlRoot;
        public IntPtr pszDisplayName;
        public IntPtr lpszTitle;
        public uint ulFlags;
        public IntPtr lpfn;
        public IntPtr lParam;
        public int iImage;
    }

    // Kernel32
    [DllImport(Kernel32, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr GetModuleHandleW(string? lpModuleName);

    [DllImport(Kernel32, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr LoadLibraryW(string lpLibFileName);

    [DllImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FreeLibrary(IntPtr hModule);

    [DllImport(Kernel32, CharSet = CharSet.Ansi, SetLastError = true, ExactSpelling = true)]
    public static extern IntPtr GetProcAddress(IntPtr hModule, string procName);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern IntPtr GlobalLock(IntPtr hMem);

    [DllImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GlobalUnlock(IntPtr hMem);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern IntPtr GlobalFree(IntPtr hMem);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern UIntPtr GlobalSize(IntPtr hMem);

    [DllImport(Kernel32, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateEventW(
        IntPtr lpEventAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool bManualReset,
        [MarshalAs(UnmanagedType.Bool)] bool bInitialState,
        string? lpName);

    [DllImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetEvent(IntPtr hEvent);

    [DllImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseHandle(IntPtr hObject);

    [DllImport(Kernel32, SetLastError = true)]
    public static extern uint WaitForMultipleObjects(
        uint nCount,
        IntPtr[] lpHandles,
        [MarshalAs(UnmanagedType.Bool)] bool bWaitAll,
        uint dwMilliseconds);

    // User32
    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterClassW(string lpClassName, IntPtr hInstance);

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern IntPtr CreateWindowExW(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int x,
        int y,
        int nWidth,
        int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnableWindow(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool bEnable);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UpdateWindow(IntPtr hWnd);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    public static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PeekMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool WaitMessage();

    [DllImport(User32)]
    public static extern uint MsgWaitForMultipleObjects(uint nCount, IntPtr pHandles, [MarshalAs(UnmanagedType.Bool)] bool bWaitAll, uint dwMilliseconds, uint dwWakeMask);

    public const uint QS_ALLINPUT = 0x04FF;

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool TranslateMessage(ref MSG lpMsg);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    public static extern IntPtr DispatchMessageW(ref MSG lpMsg);

    [DllImport(User32)]
    public static extern void PostQuitMessage(int nExitCode);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    public static extern IntPtr SendMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowTextW(IntPtr hWnd, string lpString);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    public static extern int GetWindowTextLengthW(IntPtr hWnd);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    public static extern int GetWindowTextW(IntPtr hWnd, [Out] char[] lpString, int nMaxCount);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowW(string? lpClassName, string? lpWindowName);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    public static extern IntPtr FindWindowExW(IntPtr hWndParent, IntPtr hWndChildAfter, string? lpszClass, string? lpszWindow);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetClientRect(IntPtr hWnd, out RECT lpRect);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ScreenToClient(IntPtr hWnd, ref POINT lpPoint);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [DllImport(User32, SetLastError = true)]
    public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

    [DllImport(User32)]
    public static extern IntPtr GetParent(IntPtr hWnd);

    [DllImport(User32, EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLongW32(IntPtr hWnd, int nIndex);

    [DllImport(User32, EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtrW64(IntPtr hWnd, int nIndex);

    [DllImport(User32, EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLongW32(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport(User32, EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtrW64(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    public static IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex) =>
        IntPtr.Size == 8 ? GetWindowLongPtrW64(hWnd, nIndex) : new IntPtr(GetWindowLongW32(hWnd, nIndex));

    public static IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong) =>
        IntPtr.Size == 8 ? SetWindowLongPtrW64(hWnd, nIndex, dwNewLong) : new IntPtr(SetWindowLongW32(hWnd, nIndex, dwNewLong.ToInt32()));

    [DllImport(User32, SetLastError = true)]
    public static extern IntPtr CreateIconIndirect(ref ICONINFO piconinfo);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool InvalidateRect(IntPtr hWnd, IntPtr lpRect, [MarshalAs(UnmanagedType.Bool)] bool bErase);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ValidateRect(IntPtr hWnd, IntPtr lpRect);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsZoomed(IntPtr hWnd);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsIconic(IntPtr hWnd);

    [DllImport(User32)]
    public static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT lpPaint);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT lpPaint);

    [DllImport(User32)]
    public static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport(User32)]
    public static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport(User32)]
    public static extern IntPtr SetCapture(IntPtr hWnd);

    [DllImport(User32)]
    public static extern IntPtr GetCapture();

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ReleaseCapture();

    [DllImport(User32)]
    public static extern IntPtr LoadCursorW(IntPtr hInstance, IntPtr lpCursorName);

    [DllImport(User32)]
    public static extern IntPtr LoadIconW(IntPtr hInstance, IntPtr lpIconName);

    [DllImport(User32)]
    public static extern IntPtr SetCursor(IntPtr hCursor);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport(User32, SetLastError = true)]
    public static extern IntPtr CreatePopupMenu();

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AppendMenuW(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string? lpNewItem);

    [DllImport(User32, SetLastError = true)]
    public static extern int TrackPopupMenuEx(IntPtr hMenu, uint uFlags, int x, int y, IntPtr hwnd, IntPtr lptpm);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool TrackMouseEvent(ref TRACKMOUSEEVENT lpEventTrack);

    [DllImport(User32)]
    public static extern short GetKeyState(int nVirtKey);

    [DllImport(User32)]
    public static extern int GetSystemMetrics(int nIndex);

    [DllImport(User32, ExactSpelling = true)]
    public static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

    [DllImport(User32, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    [DllImport(User32, CharSet = CharSet.Unicode, ExactSpelling = true)]
    public static extern uint RegisterWindowMessageW(string lpString);

    [DllImport(User32, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, out uint pvParam, uint fWinIni);

    [DllImport(User32, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, ref HIGHCONTRASTW pvParam, uint fWinIni);

    [DllImport(User32, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SystemParametersInfoW(uint uiAction, uint uiParam, IntPtr pvParam, uint fWinIni);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumDisplayMonitors(
        IntPtr hdc,
        IntPtr lprcClip,
        MonitorEnumProc lpfnEnum,
        IntPtr dwData);

    [DllImport(User32)]
    public static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport(User32)]
    public static extern IntPtr MonitorFromRect(ref RECT lprc, uint dwFlags);

    [DllImport(User32)]
    public static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport(User32, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetMonitorInfoW(IntPtr hMonitor, ref MONITORINFOEXW lpmi);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetProcessDpiAwarenessContext(IntPtr value);

    [DllImport(User32)]
    public static extern IntPtr GetWindowDpiAwarenessContext(IntPtr hwnd);

    [DllImport(User32)]
    public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetProcessDPIAware();

    [DllImport(User32)]
    public static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsWindow(IntPtr hWnd);

    [DllImport(User32)]
    public static extern uint GetDoubleClickTime();

    [DllImport(User32, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EnumDisplaySettingsW(string? lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool OpenClipboard(IntPtr hWndNewOwner);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool CloseClipboard();

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool EmptyClipboard();

    [DllImport(User32, SetLastError = true)]
    public static extern IntPtr SetClipboardData(uint uFormat, IntPtr hMem);

    [DllImport(User32, SetLastError = true)]
    public static extern IntPtr GetClipboardData(uint uFormat);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool IsClipboardFormatAvailable(uint format);

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern uint RegisterClipboardFormatW(string lpszFormat);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetLayeredWindowAttributes(
        IntPtr hwnd,
        uint crKey,
        byte bAlpha,
        uint dwFlags);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UpdateLayeredWindow(
        IntPtr hwnd,
        IntPtr hdcDst,
        ref POINT pptDst,
        ref SIZE psize,
        IntPtr hdcSrc,
        ref POINT pptSrc,
        uint crKey,
        ref BLENDFUNCTION pblend,
        uint dwFlags);

    // GDI32
    [DllImport(Gdi32)]
    public static extern int GetDeviceCaps(IntPtr hdc, int index);

    [DllImport(Gdi32, SetLastError = true)]
    public static extern IntPtr CreateCompatibleDC(IntPtr hdc);

    [DllImport(Gdi32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeleteDC(IntPtr hdc);

    [DllImport(Gdi32, SetLastError = true)]
    public static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

    [DllImport(Gdi32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DeleteObject(IntPtr hObject);

    [DllImport(Gdi32, SetLastError = true)]
    public static extern IntPtr CreateBitmap(int nWidth, int nHeight, uint nPlanes, uint nBitCount, IntPtr lpBits);

    [DllImport(Gdi32, SetLastError = true)]
    public static extern IntPtr CreateDIBSection(
        IntPtr hdc,
        ref BITMAPINFO pbmi,
        uint usage,
        out IntPtr ppvBits,
        IntPtr hSection,
        uint offset);

    [DllImport(Gdi32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool BitBlt(
        IntPtr hdcDest,
        int xDest,
        int yDest,
        int width,
        int height,
        IntPtr hdcSrc,
        int xSrc,
        int ySrc,
        uint rop);

    [DllImport(Gdi32)]
    public static extern int StretchDIBits(
        IntPtr hdc,
        int xDest,
        int yDest,
        int destWidth,
        int destHeight,
        int xSrc,
        int ySrc,
        int srcWidth,
        int srcHeight,
        IntPtr lpBits,
        ref BITMAPINFO lpbmi,
        uint iUsage,
        uint rop);

    [DllImport(Gdi32, SetLastError = true)]
    public static extern int ChoosePixelFormat(IntPtr hdc, ref PIXELFORMATDESCRIPTOR ppfd);

    [DllImport(Gdi32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SetPixelFormat(IntPtr hdc, int format, ref PIXELFORMATDESCRIPTOR ppfd);

    [DllImport(Gdi32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SwapBuffers(IntPtr hdc);

    // DWMAPI
    [DllImport(DwmApi)]
    public static extern int DwmSetWindowAttribute(IntPtr hwnd, int dwAttribute, ref int pvAttribute, int cbAttribute);

    [DllImport(DwmApi)]
    public static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

    [DllImport(DwmApi)]
    public static extern int DwmExtendFrameIntoClientArea(IntPtr hWnd, ref MARGINS pMarInset);

    [DllImport(DwmApi, ExactSpelling = true)]
    public static extern int DwmGetColorizationColor(
        out uint pcrColorization,
        [MarshalAs(UnmanagedType.Bool)] out bool pfOpaqueBlend);

    // OpenGL32 (WGL)
    [DllImport(OpenGl32, SetLastError = true)]
    public static extern IntPtr wglCreateContext(IntPtr hdc);

    [DllImport(OpenGl32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool wglDeleteContext(IntPtr hglrc);

    [DllImport(OpenGl32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);

    [DllImport(OpenGl32, CharSet = CharSet.Ansi, ExactSpelling = true)]
    public static extern IntPtr wglGetProcAddress(string lpszProc);

    [DllImport(OpenGl32, ExactSpelling = true)]
    public static extern IntPtr glGetString(uint name);

    [DllImport(OpenGl32, ExactSpelling = true)]
    public static extern uint glGetError();

    [DllImport(OpenGl32, ExactSpelling = true)]
    public static extern void glViewport(int x, int y, int width, int height);

    [DllImport(OpenGl32, ExactSpelling = true)]
    public static extern void glFlush();

    // IMM32 (Native IME)
    [DllImport(Imm32)]
    public static extern IntPtr ImmGetContext(IntPtr hWnd);

    [DllImport(Imm32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr hIMC);

    [DllImport(Imm32, CharSet = CharSet.Unicode)]
    public static extern int ImmGetCompositionStringW(IntPtr hIMC, uint dwIndex, byte[]? lpBuf, uint dwBufLen);

    [DllImport(Imm32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ImmSetCompositionWindow(IntPtr hIMC, ref COMPOSITIONFORM lpCompForm);

    [DllImport(Imm32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ImmSetCandidateWindow(IntPtr hIMC, ref CANDIDATEFORM lpCandidate);

    [DllImport(Imm32, CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ImmSetCompositionFontW(IntPtr hImc, ref LOGFONTW lplf);

    [DllImport(Imm32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool ImmNotifyIME(IntPtr hIMC, uint dwAction, uint dwIndex, uint dwValue);

    // SHELL32 (System Tray, Taskbar, Drag & Drop, Folder Picker)
    [DllImport(Shell32, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [DllImport(Shell32)]
    public static extern UIntPtr SHAppBarMessage(uint dwMessage, ref APPBARDATA pData);

    [DllImport(Shell32)]
    public static extern void DragAcceptFiles(IntPtr hWnd, [MarshalAs(UnmanagedType.Bool)] bool fAccept);

    [DllImport(Shell32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DragQueryPoint(IntPtr hDrop, out POINT lppt);

    [DllImport(Shell32, CharSet = CharSet.Unicode)]
    public static extern uint DragQueryFileW(IntPtr hDrop, uint iFile, [Out] char[]? lpszFile, uint cch);

    [DllImport(Shell32)]
    public static extern void DragFinish(IntPtr hDrop);

    [DllImport(Shell32, CharSet = CharSet.Unicode)]
    public static extern IntPtr SHBrowseForFolderW(ref BROWSEINFOW lpbi);

    [DllImport(Shell32, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool SHGetPathFromIDListW(IntPtr pidl, [Out] char[] pszPath);

    // COMDLG32 (Native Open / Save File Dialogs)
    [DllImport(ComDlg32, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetOpenFileNameW(ref OPENFILENAMEW lpofn);

    [DllImport(ComDlg32, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GetSaveFileNameW(ref OPENFILENAMEW lpofn);

    // OLE32 (COM Initialization, TaskbarList3, Shell Memory, OLE Drag & Drop)
    [DllImport(Ole32)]
    public static extern void CoTaskMemFree(IntPtr pv);

    [DllImport(Ole32)]
    public static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

    [DllImport(Ole32)]
    public static extern void CoUninitialize();

    [DllImport(Ole32)]
    public static extern int OleInitialize(IntPtr pvReserved);

    [DllImport(Ole32)]
    public static extern void OleUninitialize();

    [DllImport(Ole32)]
    public static extern int RegisterDragDrop(IntPtr hwnd, IntPtr pDropTarget);

    [DllImport(Ole32)]
    public static extern int RevokeDragDrop(IntPtr hwnd);

    [DllImport(Ole32)]
    public static extern int DoDragDrop(
        IntPtr pDataObj,
        IntPtr pDropSource,
        uint dwOKEffects,
        out uint pdwEffect);

    [DllImport(Ole32)]
    public static extern void ReleaseStgMedium(ref STGMEDIUM pmedium);

    [DllImport(Ole32)]
    public static extern int CoCreateInstance(
        ref Guid rclsid,
        IntPtr pUnkOuter,
        uint dwClsContext,
        ref Guid riid,
        out IntPtr ppv);

    // ADVAPI32 (Windows Registry Theme Detection & Notification)
    [DllImport(Advapi32, CharSet = CharSet.Unicode)]
    public static extern int RegGetValueW(
        IntPtr hkey,
        string? lpSubKey,
        string? lpValue,
        uint dwFlags,
        out uint pdwType,
        out int pvData,
        ref uint pcbData);

    [DllImport(Advapi32, CharSet = CharSet.Unicode)]
    public static extern int RegOpenKeyExW(
        IntPtr hKey,
        string lpSubKey,
        uint ulOptions,
        uint samDesired,
        out IntPtr phkResult);

    [DllImport(Advapi32)]
    public static extern int RegCloseKey(IntPtr hKey);

    [DllImport(Advapi32)]
    public static extern int RegNotifyChangeKeyValue(
        IntPtr hKey,
        [MarshalAs(UnmanagedType.Bool)] bool bWatchSubtree,
        uint dwNotifyFilter,
        IntPtr hEvent,
        [MarshalAs(UnmanagedType.Bool)] bool fAsynchronous);

    [DllImport(Shcore)]
    private static extern int SetProcessDpiAwareness(int awareness);

    [DllImport(Shcore, ExactSpelling = true)]
    public static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    /// <summary>
    /// Queries the effective DPI for <paramref name="hMonitor"/> via
    /// <c>shcore.dll!GetDpiForMonitor</c> (Windows 8.1+). Returns <c>0</c> on non-Windows hosts,
    /// pre-Windows 8.1 builds, or invalid monitor handles.
    /// </summary>
    public static uint TryGetDpiForMonitor(IntPtr hMonitor)
    {
        if (!PlatformInfo.IsWindows || hMonitor == IntPtr.Zero)
            return 0u;

        try
        {
            if (GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dpiX, out uint dpiY) == S_OK)
            {
                uint dpi = dpiX > 0u ? dpiX : dpiY;
                if (dpi >= 72u && dpi <= 960u)
                    return dpi;
            }
        }
        catch (DllNotFoundException)
        {
            // Pre-Windows 8.1 or environment without shcore.dll.
        }
        catch (EntryPointNotFoundException)
        {
            // GetDpiForMonitor entry point unavailable.
        }
        catch
        {
            // Defensive fallback on restricted or headless environments.
        }

        return 0u;
    }

    /// <summary>
    /// Queries a DPI-scaled Win32 system metric via <c>user32.dll!GetSystemMetricsForDpi</c>
    /// (Windows 10 1607+), falling back to <see cref="GetSystemMetrics"/> on older Windows builds
    /// and to <paramref name="fallback"/> on non-Windows hosts or failure.
    /// </summary>
    public static int TryGetSystemMetricsForDpi(int index, uint dpi, int fallback)
    {
        if (!PlatformInfo.IsWindows)
            return fallback;

        if (dpi > 0u)
        {
            uint safeDpi = dpi >= 72u && dpi <= 960u ? dpi : 96u;
            try
            {
                int value = GetSystemMetricsForDpi(index, safeDpi);
                if (value > 0)
                    return value;
            }
            catch (DllNotFoundException)
            {
                return fallback;
            }
            catch (EntryPointNotFoundException)
            {
                // Pre-Windows 10 1607; fall back to GetSystemMetrics below.
            }
            catch
            {
                // Fall back to GetSystemMetrics below.
            }
        }

        try
        {
            int value = GetSystemMetrics(index);
            if (value > 0)
                return value;
        }
        catch
        {
            // Ignore on unsupported or headless environments.
        }

        return fallback;
    }

#if !NET8_0_OR_GREATER
    // UIAUTOMATIONCORE (Accessibility Provider Lifecycle - legacy built-in COM on .NET Framework 4.8)
    [DllImport(UiAutomationCore)]
    public static extern int UiaDisconnectProvider(
        [MarshalAs(UnmanagedType.Interface)] IRawElementProviderSimple? pProvider);
#endif

    /// <summary>
    /// Safely disconnects a COM UI Automation provider from Windows UI Automation during window teardown
    /// so screen readers never invoke callbacks on a destroyed window.
    /// </summary>
    public static void TryUiaDisconnectProvider(IRawElementProviderSimple? provider)
    {
        if (!PlatformInfo.IsWindows || provider == null)
            return;

        if (provider is Win32AccessibilityProvider concrete)
        {
            concrete.Disconnect();
            return;
        }

#if !NET8_0_OR_GREATER
        try
        {
            UiaDisconnectProvider(provider);
        }
        catch
        {
            // Ignore on legacy Windows builds where UiaDisconnectProvider is unavailable.
        }
#endif
    }

    public static void TryEnablePerMonitorDpiAwareness()
    {
        if (!PlatformInfo.IsWindows)
            return;

        try
        {
            if (SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2))
                return;
        }
        catch
        {
            // Older Windows build without SetProcessDpiAwarenessContext.
        }

        try
        {
            // PROCESS_PER_MONITOR_DPI_AWARE = 2 (Windows 8.1+)
            int hr = SetProcessDpiAwareness(2);
            if (hr == 0)
                return;
        }
        catch
        {
            // shcore.dll unavailable.
        }

        try
        {
            SetProcessDPIAware();
        }
        catch
        {
            // Ignore on unsupported systems.
        }
    }

    public static float QueryDpiScaleForWindow(IntPtr hwnd)
    {
        if (!PlatformInfo.IsWindows)
            return 1f;

        if (hwnd != IntPtr.Zero)
        {
            try
            {
                uint dpi = GetDpiForWindow(hwnd);
                if (dpi >= 72 && dpi <= 960)
                    return dpi / 96f;
            }
            catch
            {
                // Fallback to Win 8.1+ GetDpiForMonitor / GDI GetDeviceCaps.
            }

            try
            {
                IntPtr hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                uint monitorDpi = TryGetDpiForMonitor(hMonitor);
                if (monitorDpi >= 72 && monitorDpi <= 960)
                    return monitorDpi / 96f;
            }
            catch
            {
                // Fallback to GDI GetDeviceCaps.
            }
        }

        IntPtr hdc = GetDC(hwnd);
        if (hdc != IntPtr.Zero)
        {
            try
            {
                int dpi = GetDeviceCaps(hdc, LOGPIXELSX);
                if (dpi >= 72 && dpi <= 960)
                    return dpi / 96f;
            }
            finally
            {
                ReleaseDC(hwnd, hdc);
            }
        }

        return 1f;
    }

    /// <summary>
    /// Queries the active vertical refresh rate of the primary display monitor via
    /// <see cref="EnumDisplaySettingsW"/>, clamped to <c>[30 .. 1000]</c> Hz.
    /// Falls back to <c>60</c> Hz on non-Windows hosts, headless sessions, or unsupported drivers.
    /// </summary>
    public static int QueryPrimaryMonitorRefreshRate()
    {
        if (!PlatformInfo.IsWindows)
            return 60;

        try
        {
            var devMode = new DEVMODEW
            {
                dmSize = (ushort)Marshal.SizeOf<DEVMODEW>()
            };

            if (EnumDisplaySettingsW(null, ENUM_CURRENT_SETTINGS, ref devMode) &&
                devMode.dmDisplayFrequency > 1)
            {
                return MathHelper.Clamp((int)devMode.dmDisplayFrequency, 30, 1000);
            }
        }
        catch
        {
            // Headless session or unsupported display driver; fall back cleanly to 60Hz.
        }

        return 60;
    }

    /// <summary>
    /// Queries the active vertical refresh rate of the display monitor currently hosting <paramref name="hwnd"/>
    /// via <c>MonitorFromWindow</c>, <c>GetMonitorInfoW</c> (<see cref="MONITORINFOEXW"/>), and
    /// <c>EnumDisplaySettingsW</c>, clamped to <c>[30 .. 1000]</c> Hz.
    /// Falls back cleanly to <see cref="QueryPrimaryMonitorRefreshRate"/> when <paramref name="hwnd"/> is null
    /// or the target display cannot be queried.
    /// </summary>
    public static int QueryMonitorRefreshRate(IntPtr hwnd)
    {
        if (!PlatformInfo.IsWindows)
            return 60;

        if (hwnd != IntPtr.Zero)
        {
            try
            {
                IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
                if (monitor != IntPtr.Zero)
                {
                    var monitorInfo = new MONITORINFOEXW
                    {
                        cbSize = (uint)Marshal.SizeOf<MONITORINFOEXW>()
                    };
                    if (GetMonitorInfoW(monitor, ref monitorInfo) &&
                        !string.IsNullOrWhiteSpace(monitorInfo.szDevice))
                    {
                        var devMode = new DEVMODEW
                        {
                            dmSize = (ushort)Marshal.SizeOf<DEVMODEW>()
                        };
                        if (EnumDisplaySettingsW(monitorInfo.szDevice, ENUM_CURRENT_SETTINGS, ref devMode) &&
                            devMode.dmDisplayFrequency > 1)
                        {
                            return MathHelper.Clamp((int)devMode.dmDisplayFrequency, 30, 1000);
                        }
                    }
                }
            }
            catch
            {
                // Fall back to primary display refresh rate on unsupported or headless environments.
            }
        }

        return QueryPrimaryMonitorRefreshRate();
    }

    public static void ApplyDwmWindowChrome(IntPtr hwnd, bool darkMode = false, bool roundedCorners = true)
    {
        ApplyDwmWindowChrome(hwnd, darkMode, roundedCorners, MacWindowBackdropType.None);
    }

    public static void ApplyDwmWindowChrome(
        IntPtr hwnd,
        bool darkMode,
        bool roundedCorners,
        MacWindowBackdropType backdrop)
    {
        if (hwnd == IntPtr.Zero)
            return;

        ApplyDwmFrameMargins(hwnd, extendEntireClientArea: backdrop != MacWindowBackdropType.None);

        if (roundedCorners)
        {
            try
            {
                int preference = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
            }
            catch
            {
                // Pre-Windows 11 build.
            }
        }

        try
        {
            int useDark = darkMode ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
        }
        catch
        {
            // Ignore if unsupported.
        }
    }

    /// <summary>
    /// Maps a <see cref="MacWindowBackdropType"/> to the Windows 11 <c>DWM_SYSTEMBACKDROP_TYPE</c> attribute value.
    /// </summary>
    public static int MapBackdropTypeToDwm(MacWindowBackdropType backdrop) => backdrop switch
    {
        MacWindowBackdropType.Mica => DWMSBT_MAINWINDOW,
        MacWindowBackdropType.Acrylic => DWMSBT_TRANSIENTWINDOW,
        MacWindowBackdropType.Tabbed => DWMSBT_TABBEDWINDOW,
        MacWindowBackdropType.MicaAlt => DWMSBT_TABBEDWINDOW,
        _ => DWMSBT_NONE
    };

    /// <summary>
    /// Maps a <see cref="MacTaskbarProgressState"/> to its Win32 <c>ITaskbarList3</c> <c>TBPFLAG</c> bitmask.
    /// </summary>
    public static uint MapTaskbarProgressState(MacTaskbarProgressState state) => state switch
    {
        MacTaskbarProgressState.Indeterminate => TBPF_INDETERMINATE,
        MacTaskbarProgressState.Normal => TBPF_NORMAL,
        MacTaskbarProgressState.Error => TBPF_ERROR,
        MacTaskbarProgressState.Paused => TBPF_PAUSED,
        _ => TBPF_NOPROGRESS
    };

    /// <summary>
    /// Applies Windows 11 Mica / Acrylic / Tabbed system backdrop via <c>DWMWA_SYSTEMBACKDROP_TYPE (38)</c>
    /// and adjusts DWM client frame margins accordingly.
    /// </summary>
    public static void ApplyDwmBackdrop(IntPtr hwnd, MacWindowBackdropType backdrop)
    {
        if (!PlatformInfo.IsWindows || hwnd == IntPtr.Zero)
            return;

        ApplyDwmFrameMargins(hwnd, extendEntireClientArea: backdrop != MacWindowBackdropType.None);

        try
        {
            int dwmValue = MapBackdropTypeToDwm(backdrop);
            DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref dwmValue, sizeof(int));
        }
        catch
        {
            // Pre-Windows 11 22H2 or DWM unavailable.
        }
    }

    private static void ApplyDwmFrameMargins(IntPtr hwnd, bool extendEntireClientArea)
    {
        if (!PlatformInfo.IsWindows || hwnd == IntPtr.Zero)
            return;

        try
        {
            var margins = extendEntireClientArea
                ? new MARGINS
                {
                    cxLeftWidth = -1,
                    cxRightWidth = -1,
                    cyTopHeight = -1,
                    cyBottomHeight = -1
                }
                : new MARGINS
                {
                    cxLeftWidth = 0,
                    cxRightWidth = 0,
                    cyTopHeight = 0,
                    cyBottomHeight = 1
                };

            DwmExtendFrameIntoClientArea(hwnd, ref margins);
        }
        catch
        {
            // DWM unavailable.
        }
    }

    /// <summary>
    /// Temporarily disables or restores Windows DWM built-in minimize/restore animations so
    /// custom MacUI.Sharp Genie/Scale transitions never double-animate.
    /// </summary>
    public static void SetDwmTransitionsDisabled(IntPtr hwnd, bool disabled)
    {
        if (!PlatformInfo.IsWindows || hwnd == IntPtr.Zero)
            return;

        try
        {
            int value = disabled ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_TRANSITIONS_FORCEDISABLED, ref value, sizeof(int));
        }
        catch
        {
            // DWM unavailable on legacy/headless environments.
        }
    }

    /// <summary>
    /// Cloaks or uncloaks <paramref name="hwnd"/> via <c>DWMWA_CLOAK (13)</c> so DWM hides the window's
    /// visual surface without removing its taskbar button, reordering taskbar entries, or dropping focus.
    /// Returns <see langword="true"/> when DWM accepted the cloak attribute.
    /// </summary>
    public static bool TrySetWindowCloaked(IntPtr hwnd, bool cloaked)
    {
        if (!PlatformInfo.IsWindows || hwnd == IntPtr.Zero)
            return false;

        try
        {
            int value = cloaked ? 1 : 0;
            return DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref value, sizeof(int)) == 0;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Queries the exact visible screen rectangle of <paramref name="hwnd"/> in physical screen pixels,
    /// eliminating the invisible Win10/11 resize shadow overhang and the 8 px maximized frame bleed so
    /// layered minimize/maximize overlays start at exact 1:1 pixel alignment with the real window.
    /// </summary>
    public static bool TryGetVisibleWindowScreenRect(
        IntPtr hwnd,
        bool borderlessCustomChrome,
        out MacRect visibleRect)
    {
        visibleRect = MacRect.Empty;
        if (!PlatformInfo.IsWindows || hwnd == IntPtr.Zero || IsIconic(hwnd))
            return false;

        if (borderlessCustomChrome)
        {
            if (GetClientRect(hwnd, out RECT clientRc) &&
                clientRc.Width > 0 &&
                clientRc.Height > 0)
            {
                var origin = new POINT { X = 0, Y = 0 };
                if (ClientToScreen(hwnd, ref origin) &&
                    origin.X > -30000 &&
                    origin.Y > -30000)
                {
                    visibleRect = new MacRect(origin.X, origin.Y, clientRc.Width, clientRc.Height);
                    return true;
                }
            }
        }
        else
        {
            try
            {
                if (DwmGetWindowAttribute(
                        hwnd,
                        DWMWA_EXTENDED_FRAME_BOUNDS,
                        out RECT extendedRc,
                        Marshal.SizeOf<RECT>()) == 0 &&
                    extendedRc.Width > 0 &&
                    extendedRc.Height > 0 &&
                    extendedRc.Left > -30000 &&
                    extendedRc.Top > -30000)
                {
                    visibleRect = new MacRect(extendedRc.Left, extendedRc.Top, extendedRc.Width, extendedRc.Height);
                    return true;
                }
            }
            catch
            {
                // Fall back to GetWindowRect when DWM is unavailable.
            }
        }

        if (GetWindowRect(hwnd, out RECT winRc) &&
            winRc.Width > 0 &&
            winRc.Height > 0 &&
            winRc.Left > -30000 &&
            winRc.Top > -30000)
        {
            visibleRect = new MacRect(winRc.Left, winRc.Top, winRc.Width, winRc.Height);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Detects the active Windows taskbar edge and computes the target dock rectangle for
    /// <paramref name="hwnd"/>, preferring the application's real Windows 10/11 taskbar button
    /// via UI Automation, then the live taskbar cursor anchor (when clicked on the taskbar), and
    /// finally falling back to a window-aligned taskbar slot on the active monitor.
    /// </summary>
    public static void QueryTaskbarEdgeAndTarget(
        IntPtr hwnd,
        out MacDockEdge edge,
        out MacRect targetScreenRect)
    {
        if (!TryGetVisibleWindowScreenRect(hwnd, borderlessCustomChrome: true, out MacRect windowRect))
        {
            windowRect = MacRect.Empty;
        }

        QueryTaskbarEdgeAndTarget(hwnd, windowRect, out edge, out targetScreenRect);
    }

    /// <summary>
    /// Detects the active Windows taskbar edge and resolves the target dock rectangle for
    /// <paramref name="hwnd"/> using <paramref name="referenceWindowScreenRect"/> as the
    /// reference window location (useful when restoring an already-minimized window).
    /// </summary>
    public static void QueryTaskbarEdgeAndTarget(
        IntPtr hwnd,
        MacRect referenceWindowScreenRect,
        out MacDockEdge edge,
        out MacRect targetScreenRect)
    {
        QueryTaskbarEdgeAndTarget(
            hwnd,
            referenceWindowScreenRect,
            cachedButtonRect: MacRect.Empty,
            cachedEdge: MacDockEdge.Bottom,
            out edge,
            out targetScreenRect);
    }

    /// <summary>
    /// Detects the active Windows taskbar edge and resolves the application's exact taskbar icon target:
    /// (1) live Windows 10/11 taskbar button via UI Automation (<c>Shell_SecondaryTrayWnd</c> / <c>Shell_TrayWnd</c>),
    /// (2) live cursor position when clicking on the taskbar strip,
    /// (3) optional <paramref name="cachedButtonRect"/> captured before minimization,
    /// (4) window-aligned fallback slot along the active monitor's taskbar.
    /// </summary>
    internal static void QueryTaskbarEdgeAndTarget(
        IntPtr hwnd,
        MacRect referenceWindowScreenRect,
        MacRect cachedButtonRect,
        MacDockEdge cachedEdge,
        out MacDockEdge edge,
        out MacRect targetScreenRect)
    {
        float dpiScale = PlatformInfo.IsWindows ? QueryDpiScaleForWindow(hwnd) : 1f;
        MacRect monitorRect = QueryMonitorBounds(hwnd, referenceWindowScreenRect, out MacRect workRect);
        MacRect taskbarRect = MacRect.Empty;
        MacDockEdge detectedEdge = MacDockEdge.Bottom;

        if (PlatformInfo.IsWindows)
        {
            try
            {
                var abd = new APPBARDATA
                {
                    cbSize = (uint)Marshal.SizeOf<APPBARDATA>()
                };

                if (SHAppBarMessage(ABM_GETTASKBARPOS, ref abd) != UIntPtr.Zero &&
                    abd.rc.Width > 0 &&
                    abd.rc.Height > 0)
                {
                    detectedEdge = Win32GenieMathHelper.MapAppBarEdge(abd.uEdge);
                    taskbarRect = new MacRect(abd.rc.Left, abd.rc.Top, abd.rc.Width, abd.rc.Height);

                    // If the window resides on a secondary monitor that has its own taskbar strip,
                    // align to that monitor's taskbar so animations stay on the active monitor.
                    bool intersectsMonitor =
                        taskbarRect.Right > monitorRect.Left &&
                        taskbarRect.Left < monitorRect.Right &&
                        taskbarRect.Bottom > monitorRect.Top &&
                        taskbarRect.Top < monitorRect.Bottom;

                    if (!intersectsMonitor &&
                        Win32GenieMathHelper.TryInferMonitorTaskbarStrip(monitorRect, workRect, detectedEdge, out MacRect secondaryBar))
                    {
                        taskbarRect = secondaryBar;
                    }
                }
            }
            catch
            {
                // Ignore shell query errors and fall through to monitor work-area / fallback taskbar.
            }

            if (taskbarRect.Width <= 0f || taskbarRect.Height <= 0f)
            {
                if (Win32GenieMathHelper.TryInferMonitorTaskbarStrip(monitorRect, workRect, MacDockEdge.Bottom, out MacRect inferredBottom))
                {
                    detectedEdge = MacDockEdge.Bottom;
                    taskbarRect = inferredBottom;
                }
                else if (Win32GenieMathHelper.TryInferMonitorTaskbarStrip(monitorRect, workRect, MacDockEdge.Top, out MacRect inferredTop))
                {
                    detectedEdge = MacDockEdge.Top;
                    taskbarRect = inferredTop;
                }
                else if (Win32GenieMathHelper.TryInferMonitorTaskbarStrip(monitorRect, workRect, MacDockEdge.Left, out MacRect inferredLeft))
                {
                    detectedEdge = MacDockEdge.Left;
                    taskbarRect = inferredLeft;
                }
                else if (Win32GenieMathHelper.TryInferMonitorTaskbarStrip(monitorRect, workRect, MacDockEdge.Right, out MacRect inferredRight))
                {
                    detectedEdge = MacDockEdge.Right;
                    taskbarRect = inferredRight;
                }
                else
                {
                    detectedEdge = MacDockEdge.Bottom;
                    taskbarRect = Win32GenieMathHelper.ComputeFallbackTaskbarRect(monitorRect, detectedEdge, dpiScale);
                }
            }

            // Tier 1: Locate the exact application icon on the Windows 10/11 taskbar via UI Automation.
            if (Win32TaskbarButtonLocator.TryLocateTaskbarButtonRect(
                    hwnd,
                    monitorRect,
                    detectedEdge,
                    out MacRect uiaButtonRect,
                    out MacRect uiaTrayRect,
                    out MacDockEdge uiaEdge))
            {
                edge = uiaEdge;
                targetScreenRect = Win32GenieMathHelper.NormalizeTaskbarButtonTargetRect(
                    uiaButtonRect,
                    uiaTrayRect,
                    uiaEdge,
                    dpiScale);
                return;
            }

            // Tier 2: When user clicked a taskbar/dock icon to minimize or restore, anchor to the live cursor inside the taskbar.
            if (GetCursorPos(out POINT cursorPt) &&
                Win32GenieMathHelper.TryComputeCursorTaskbarTargetRect(
                    new MacPoint(cursorPt.X, cursorPt.Y),
                    taskbarRect,
                    detectedEdge,
                    dpiScale,
                    out MacRect cursorTarget))
            {
                edge = detectedEdge;
                targetScreenRect = cursorTarget;
                return;
            }

            // Tier 3: Reuse the last verified taskbar icon rectangle captured before minimization (e.g. during restore).
            if (cachedButtonRect.Width > 0f && cachedButtonRect.Height > 0f)
            {
                edge = cachedEdge;
                targetScreenRect = cachedButtonRect;
                return;
            }

            edge = detectedEdge;
            targetScreenRect = Win32GenieMathHelper.ComputeTaskbarTargetRect(
                referenceWindowScreenRect,
                taskbarRect,
                detectedEdge,
                dpiScale);
            return;
        }

        edge = MacDockEdge.Bottom;
        MacRect fallbackBar = Win32GenieMathHelper.ComputeFallbackTaskbarRect(monitorRect, edge, dpiScale);
        targetScreenRect = Win32GenieMathHelper.ComputeTaskbarTargetRect(
            referenceWindowScreenRect,
            fallbackBar,
            edge,
            dpiScale);
    }

    private static MacRect QueryMonitorBounds(IntPtr hwnd, MacRect referenceWindowScreenRect, out MacRect workRect)
    {
        if (PlatformInfo.IsWindows)
        {
            try
            {
                IntPtr monitor = IntPtr.Zero;
                if (referenceWindowScreenRect.Width > 0f && referenceWindowScreenRect.Height > 0f)
                {
                    var refRc = new RECT
                    {
                        Left = (int)Math.Floor(referenceWindowScreenRect.Left),
                        Top = (int)Math.Floor(referenceWindowScreenRect.Top),
                        Right = (int)Math.Ceiling(referenceWindowScreenRect.Right),
                        Bottom = (int)Math.Ceiling(referenceWindowScreenRect.Bottom)
                    };
                    monitor = MonitorFromRect(ref refRc, MONITOR_DEFAULTTONEAREST);
                }

                if (monitor == IntPtr.Zero && hwnd != IntPtr.Zero)
                    monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);

                if (monitor != IntPtr.Zero)
                {
                    var info = new MONITORINFO
                    {
                        cbSize = (uint)Marshal.SizeOf<MONITORINFO>()
                    };
                    if (GetMonitorInfoW(monitor, ref info) &&
                        info.rcMonitor.Width > 0 &&
                        info.rcMonitor.Height > 0)
                    {
                        workRect = new MacRect(
                            info.rcWork.Left,
                            info.rcWork.Top,
                            Math.Max(0, info.rcWork.Width),
                            Math.Max(0, info.rcWork.Height));
                        return new MacRect(
                            info.rcMonitor.Left,
                            info.rcMonitor.Top,
                            info.rcMonitor.Width,
                            info.rcMonitor.Height);
                    }
                }

                int screenW = GetSystemMetrics(SM_CXSCREEN);
                int screenH = GetSystemMetrics(SM_CYSCREEN);
                if (screenW > 0 && screenH > 0)
                {
                    var screenRect = new MacRect(0f, 0f, screenW, screenH);
                    workRect = screenRect;
                    return screenRect;
                }
            }
            catch
            {
                // Fall back to nominal 1920x1080 display bounds.
            }
        }

        var fallback = new MacRect(0f, 0f, 1920f, 1080f);
        workRect = fallback;
        return fallback;
    }

    /// <summary>
    /// Requests 1 ms multimedia timer granularity on Windows so <c>MsgWaitForMultipleObjects</c> and
    /// <c>Thread.Sleep</c> do not quantize to 15.625 ms ticks during 60–240 Hz animations.
    /// Must be paired with <see cref="TryEndHighResolutionTimer"/> in a <c>finally</c> block.
    /// </summary>
    [DllImport(WinMm, ExactSpelling = true)]
    public static extern uint timeBeginPeriod(uint uPeriod);

    [DllImport(WinMm, ExactSpelling = true)]
    public static extern uint timeEndPeriod(uint uPeriod);

    [DllImport(DwmApi, ExactSpelling = true)]
    public static extern int DwmFlush();

    public static bool TryBeginHighResolutionTimer(uint periodMs = 1)
    {
        if (!PlatformInfo.IsWindows)
            return false;

        try
        {
            return timeBeginPeriod(periodMs) == 0;
        }
        catch
        {
            return false;
        }
    }

    public static void TryEndHighResolutionTimer(uint periodMs = 1)
    {
        if (!PlatformInfo.IsWindows)
            return;

        try
        {
            timeEndPeriod(periodMs);
        }
        catch
        {
            // Ignore cleanup errors on minimal Windows environments.
        }
    }

    /// <summary>
    /// Blocks until the next Desktop Window Manager (DWM) composition VBlank so layered-window
    /// animations present tear-free at exact display refresh cadence (60 / 120 / 144 / 240 Hz).
    /// </summary>
    public static bool TryDwmFlush()
    {
        if (!PlatformInfo.IsWindows)
            return false;

        try
        {
            return DwmFlush() == 0;
        }
        catch
        {
            return false;
        }
    }

    public static int LowWord(IntPtr value) => unchecked((ushort)(value.ToInt64() & 0xFFFF));

    public static int HighWord(IntPtr value) => unchecked((ushort)((value.ToInt64() >> 16) & 0xFFFF));

    public static int SignedLowWord(IntPtr value) => unchecked((short)(value.ToInt64() & 0xFFFF));

    public static int SignedHighWord(IntPtr value) => unchecked((short)((value.ToInt64() >> 16) & 0xFFFF));

    public static MacKeyModifiers GetCurrentKeyModifiers()
    {
        MacKeyModifiers modifiers = MacKeyModifiers.None;
        if ((GetKeyState(VK_SHIFT) & 0x8000) != 0) modifiers |= MacKeyModifiers.Shift;
        if ((GetKeyState(VK_CONTROL) & 0x8000) != 0) modifiers |= MacKeyModifiers.Control;
        if ((GetKeyState(VK_MENU) & 0x8000) != 0) modifiers |= MacKeyModifiers.Alt;
        if ((GetKeyState(VK_LWIN) & 0x8000) != 0 || (GetKeyState(VK_RWIN) & 0x8000) != 0)
            modifiers |= MacKeyModifiers.Meta;
        return modifiers;
    }

    public static MacKey MapVirtualKey(int vk)
    {
        if (vk >= 'A' && vk <= 'Z')
            return (MacKey)((int)MacKey.A + (vk - 'A'));

        if (vk >= '0' && vk <= '9')
            return (MacKey)((int)MacKey.D0 + (vk - '0'));

        if (vk >= VK_F1 && vk <= VK_F12)
            return (MacKey)((int)MacKey.F1 + (vk - VK_F1));

        return vk switch
        {
            VK_BACK => MacKey.Backspace,
            VK_TAB => MacKey.Tab,
            VK_RETURN => MacKey.Enter,
            VK_ESCAPE => MacKey.Escape,
            VK_SPACE => MacKey.Space,
            VK_LEFT => MacKey.Left,
            VK_UP => MacKey.Up,
            VK_RIGHT => MacKey.Right,
            VK_DOWN => MacKey.Down,
            VK_DELETE => MacKey.Delete,
            VK_HOME => MacKey.Home,
            VK_END => MacKey.End,
            VK_PRIOR => MacKey.PageUp,
            VK_NEXT => MacKey.PageDown,
            VK_OEM_MINUS => MacKey.Minus,
            VK_OEM_PLUS => MacKey.Equal,
            VK_OEM_4 => MacKey.LeftBracket,
            VK_OEM_6 => MacKey.RightBracket,
            VK_OEM_5 => MacKey.Backslash,
            VK_OEM_1 => MacKey.Semicolon,
            VK_OEM_7 => MacKey.Quote,
            VK_OEM_COMMA => MacKey.Comma,
            VK_OEM_PERIOD => MacKey.Period,
            VK_OEM_2 => MacKey.Slash,
            VK_OEM_3 => MacKey.Grave,
            _ => MacKey.Unknown
        };
    }

    public static int MapCursorId(MacCursorType cursor) => cursor switch
    {
        MacCursorType.Hand => IDC_HAND,
        MacCursorType.IBeam => IDC_IBEAM,
        MacCursorType.ResizeHorizontal => IDC_SIZEWE,
        MacCursorType.ResizeVertical => IDC_SIZENS,
        MacCursorType.ResizeNwSe => IDC_SIZENWSE,
        MacCursorType.ResizeNeSw => IDC_SIZENESW,
        _ => IDC_ARROW
    };

    public static int MapHitTestResult(MacHitTestResult result) => result switch
    {
        MacHitTestResult.Caption => HTCAPTION,
        MacHitTestResult.MaximizeButton => HTMAXBUTTON,
        MacHitTestResult.ResizeLeft => HTLEFT,
        MacHitTestResult.ResizeRight => HTRIGHT,
        MacHitTestResult.ResizeTop => HTTOP,
        MacHitTestResult.ResizeBottom => HTBOTTOM,
        MacHitTestResult.ResizeTopLeft => HTTOPLEFT,
        MacHitTestResult.ResizeTopRight => HTTOPRIGHT,
        MacHitTestResult.ResizeBottomLeft => HTBOTTOMLEFT,
        MacHitTestResult.ResizeBottomRight => HTBOTTOMRIGHT,
        _ => HTCLIENT
    };
}
