using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Low-level Linux X11, XInput2, Xcursor, XShape, XRandR, XIM, GLX, EGL, and dynamic loader (<c>libdl</c>)
/// P/Invoke declarations and C-ABI interop structures.
/// Intended for internal Linux platform backend and advanced interop use; compatible with .NET Framework 4.8
/// and .NET 8-11 (including NativeAOT).
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class X11Native
{
    public const string LibX11 = "libX11.so.6";
    public const string LibXi = "libXi.so.6";
    public const string LibXcursor = "libXcursor.so.1";
    public const string LibXext = "libXext.so.6";
    public const string LibGl = "libGL.so.1";
    public const string LibEgl = "libEGL.so.1";
    public const string LibXrandr = "libXrandr.so.2";
    public const string LibDbus = "libdbus-1.so.3";
    public const string LibDl = "libdl.so.2";
    public const string LibC = "libc";

    // dlopen flags
    public const int RTLD_LAZY = 0x0001;
    public const int RTLD_NOW = 0x0002;
    public const int RTLD_LOCAL = 0x0000;

    // X11 Window classes & visual classes
    public const int InputOutput = 1;
    public const int TrueColor = 4;
    public const int ZPixmap = 2;
    public const int AllocNone = 0;

    // XSetWindowAttributes value masks
    public const ulong CWBackPixel = 1UL << 1;
    public const ulong CWBorderPixel = 1UL << 3;
    public const ulong CWOverrideRedirect = 1UL << 9;
    public const ulong CWSaveUnder = 1UL << 10;
    public const ulong CWEventMask = 1UL << 11;
    public const ulong CWColormap = 1UL << 13;

    // Event Masks
    public const long KeyPressMask = 1L << 0;
    public const long KeyReleaseMask = 1L << 1;
    public const long ButtonPressMask = 1L << 2;
    public const long ButtonReleaseMask = 1L << 3;
    public const long EnterWindowMask = 1L << 4;
    public const long LeaveWindowMask = 1L << 5;
    public const long PointerMotionMask = 1L << 6;
    public const long ButtonMotionMask = 1L << 13;
    public const long ExposureMask = 1L << 15;
    public const long StructureNotifyMask = 1L << 17;
    public const long SubstructureRedirectMask = 1L << 20;
    public const long SubstructureNotifyMask = 1L << 19;
    public const long FocusChangeMask = 1L << 21;
    public const long PropertyChangeMask = 1L << 22;
    public const long OwnerGrabButtonMask = 1L << 24;

    // Pointer / Keyboard grab constants
    public const int GrabModeSync = 0;
    public const int GrabModeAsync = 1;
    public const int GrabSuccess = 0;
    public const int AlreadyGrabbed = 1;
    public const int GrabInvalidTime = 2;
    public const int GrabNotViewable = 3;
    public const int GrabFrozen = 4;

    // Event Types
    public const int KeyPress = 2;
    public const int KeyRelease = 3;
    public const int ButtonPress = 4;
    public const int ButtonRelease = 5;
    public const int MotionNotify = 6;
    public const int EnterNotify = 7;
    public const int LeaveNotify = 8;
    public const int FocusIn = 9;
    public const int FocusOut = 10;
    public const int Expose = 12;
    public const int DestroyNotify = 17;
    public const int UnmapNotify = 18;
    public const int MapNotify = 19;
    public const int ConfigureNotify = 22;
    public const int PropertyNotify = 28;
    public const int SelectionClear = 29;
    public const int SelectionRequest = 30;
    public const int SelectionNotify = 31;
    public const int ClientMessage = 33;
    public const int GenericEvent = 35;

    // XInput2 2.2+ constants (<X11/extensions/XI2.h>)
    public const int XIAllDevices = 0;
    public const int XIAllMasterDevices = 1;
    public const int XIMasterPointer = 1;
    public const int XIMasterKeyboard = 2;
    public const int XISlavePointer = 3;
    public const int XISlaveKeyboard = 4;
    public const int XIFloatingSlave = 5;
    public const int XI_DeviceChanged = 1;
    public const int XI_KeyPress = 2;
    public const int XI_KeyRelease = 3;
    public const int XI_ButtonPress = 4;
    public const int XI_ButtonRelease = 5;
    public const int XI_Motion = 6;
    public const int XI_Enter = 7;
    public const int XI_Leave = 8;
    public const int XI_FocusIn = 9;
    public const int XI_FocusOut = 10;
    public const int XI_HierarchyChanged = 11;
    public const int XI_PropertyEvent = 12;
    public const int XI_RawMotion = 17;
    public const int XI_TouchBegin = 18;
    public const int XI_TouchUpdate = 19;
    public const int XI_TouchEnd = 20;
    public const int XIKeyClass = 0;
    public const int XIButtonClass = 1;
    public const int XIValuatorClass = 2;
    public const int XIScrollClass = 3;
    public const int XITouchClass = 8;
    public const int XIScrollTypeVertical = 1;
    public const int XIScrollTypeHorizontal = 2;
    public const int XIScrollFlagNoEmulation = 1 << 0;
    public const int XIScrollFlagPreferred = 1 << 1;
    public const int XIModeRelative = 0;
    public const int XIModeAbsolute = 1;
    public const int XISlaveSwitch = 1;
    public const int XIDeviceChange = 2;
    public const int XIPointerEmulated = 1 << 16;

    // Selection & Predefined Atoms
    public const long CurrentTime = 0L;
    public const int XA_ATOM = 4;
    public const int XA_CARDINAL = 6;
    public const int XA_STRING = 31;

    // X11 Modifier & Button Masks
    public const uint ShiftMask = 1u << 0;
    public const uint ControlMask = 1u << 2;
    public const uint Mod1Mask = 1u << 3; // Alt
    public const uint Mod4Mask = 1u << 6; // Super / Meta
    public const uint Button1Mask = 1u << 8;
    public const uint Button2Mask = 1u << 9;
    public const uint Button3Mask = 1u << 10;

    // XShape extension constants
    public const int ShapeSet = 0;
    public const int ShapeUnion = 1;
    public const int ShapeIntersect = 2;
    public const int ShapeSubtract = 3;
    public const int ShapeInvert = 4;
    public const int ShapeBounding = 0;
    public const int ShapeClip = 1;
    public const int ShapeInput = 2;
    public const int Unsorted = 0;
    public const int YXBanded = 3;

    // XRandR hotplug & mode constants (<X11/extensions/randr.h>)
    public const int RRScreenChangeNotifyMask = 1;
    public const int RRCrtcChangeNotifyMask = 2;
    public const int RROutputChangeNotifyMask = 4;
    public const int RROutputPropertyNotifyMask = 8;
    public const int RRScreenChangeNotify = 0;
    public const int RRNotify = 1;
    public const int RRNotify_CrtcChange = 0;
    public const int RRNotify_OutputChange = 1;
    public const int RRNotify_OutputProperty = 2;
    public const ushort RR_Connected = 0;
    public const ushort RR_Disconnected = 1;
    public const ushort RR_UnknownConnection = 2;
    public const uint RR_Interlace = 0x00000010u;
    public const uint RR_DoubleScan = 0x00000020u;

    // Property Modes
    public const int PropModeReplace = 0;

    // _NET_WM_STATE actions
    public const int _NET_WM_STATE_REMOVE = 0;
    public const int _NET_WM_STATE_ADD = 1;
    public const int _NET_WM_STATE_TOGGLE = 2;

    // _NET_WM_MOVERESIZE directions
    public const int _NET_WM_MOVERESIZE_SIZE_TOPLEFT = 0;
    public const int _NET_WM_MOVERESIZE_SIZE_TOP = 1;
    public const int _NET_WM_MOVERESIZE_SIZE_TOPRIGHT = 2;
    public const int _NET_WM_MOVERESIZE_SIZE_RIGHT = 3;
    public const int _NET_WM_MOVERESIZE_SIZE_BOTTOMRIGHT = 4;
    public const int _NET_WM_MOVERESIZE_SIZE_BOTTOM = 5;
    public const int _NET_WM_MOVERESIZE_SIZE_BOTTOMLEFT = 6;
    public const int _NET_WM_MOVERESIZE_SIZE_LEFT = 7;
    public const int _NET_WM_MOVERESIZE_MOVE = 8;

    // Standard X11 cursor font shapes (cursorfont.h)
    public const uint XC_left_ptr = 68;
    public const uint XC_hand2 = 60;
    public const uint XC_xterm = 152;
    public const uint XC_sb_h_double_arrow = 108;
    public const uint XC_sb_v_double_arrow = 116;
    public const uint XC_top_left_corner = 134;
    public const uint XC_top_right_corner = 136;

    // Motif WM hints flags & functions
    public const long MWM_HINTS_FUNCTIONS = 1L << 0;
    public const long MWM_HINTS_DECORATIONS = 1L << 1;
    public const long MWM_FUNC_ALL = 1L << 0;
    public const long MWM_FUNC_RESIZE = 1L << 1;
    public const long MWM_FUNC_MOVE = 1L << 2;
    public const long MWM_FUNC_MINIMIZE = 1L << 3;
    public const long MWM_FUNC_MAXIMIZE = 1L << 4;
    public const long MWM_FUNC_CLOSE = 1L << 5;

    // XSizeHints flags
    public const long PMinSize = 1L << 4;
    public const long PMaxSize = 1L << 5;

    // OpenGL / GLX constants
    public const uint GL_NO_ERROR = 0;
    public const uint GL_VENDOR = 0x1F00;
    public const uint GL_RENDERER = 0x1F01;
    public const uint GL_VERSION = 0x1F02;
    public const uint GL_GUILTY_CONTEXT_RESET_ARB = 0x8253;
    public const uint GL_INNOCENT_CONTEXT_RESET_ARB = 0x8254;
    public const uint GL_UNKNOWN_CONTEXT_RESET_ARB = 0x8255;

    public const int GLX_RGBA = 4;
    public const int GLX_DOUBLEBUFFER = 5;
    public const int GLX_RED_SIZE = 8;
    public const int GLX_GREEN_SIZE = 9;
    public const int GLX_BLUE_SIZE = 10;
    public const int GLX_ALPHA_SIZE = 11;
    public const int GLX_DEPTH_SIZE = 12;
    public const int GLX_STENCIL_SIZE = 13;
    public const int GLX_X_VISUAL_TYPE = 0x22;
    public const int GLX_NONE = 0x8000;
    public const int GLX_TRUE_COLOR = 0x8002;
    public const int GLX_VISUAL_ID = 0x800B;
    public const int GLX_DRAWABLE_TYPE = 0x8010;
    public const int GLX_RENDER_TYPE = 0x8011;
    public const int GLX_X_RENDERABLE = 0x8012;
    public const int GLX_WINDOW_BIT = 0x00000001;
    public const int GLX_RGBA_BIT = 0x00000001;

    // GLX_ARB_create_context / GLX_ARB_create_context_profile / GLX_ARB_create_context_robustness
    public const int GLX_CONTEXT_MAJOR_VERSION_ARB = 0x2091;
    public const int GLX_CONTEXT_MINOR_VERSION_ARB = 0x2092;
    public const int GLX_CONTEXT_FLAGS_ARB = 0x2094;
    public const int GLX_CONTEXT_ROBUST_ACCESS_BIT_ARB = 0x00000004;
    public const int GLX_CONTEXT_PROFILE_MASK_ARB = 0x9126;
    public const int GLX_CONTEXT_CORE_PROFILE_BIT_ARB = 0x00000001;
    public const int GLX_CONTEXT_COMPATIBILITY_PROFILE_BIT_ARB = 0x00000002;
    public const int GLX_CONTEXT_RESET_NOTIFICATION_STRATEGY_ARB = 0x8256;
    public const int GLX_LOSE_CONTEXT_ON_RESET_ARB = 0x8252;
    public const int GLX_NO_RESET_NOTIFICATION_ARB = 0x8261;

    // EGL constants
    public const int EGL_NONE = 0x3038;
    public const int EGL_RED_SIZE = 0x3024;
    public const int EGL_GREEN_SIZE = 0x3023;
    public const int EGL_BLUE_SIZE = 0x3022;
    public const int EGL_ALPHA_SIZE = 0x3021;
    public const int EGL_DEPTH_SIZE = 0x3025;
    public const int EGL_STENCIL_SIZE = 0x3026;
    public const int EGL_SURFACE_TYPE = 0x3033;
    public const int EGL_WINDOW_BIT = 0x0004;
    public const int EGL_RENDERABLE_TYPE = 0x3040;
    public const int EGL_OPENGL_ES2_BIT = 0x0004;
    public const int EGL_OPENGL_ES3_BIT = 0x0040;
    public const int EGL_OPENGL_BIT = 0x0008;
    public const int EGL_OPENGL_ES_API = 0x30A0;
    public const int EGL_OPENGL_API = 0x30A2;
    public const int EGL_CONTEXT_CLIENT_VERSION = 0x3098;
    public const int EGL_NATIVE_VISUAL_ID = 0x302E;
    public const int EGL_SUCCESS = 0x3000;
    public const int EGL_BAD_CONTEXT = 0x3006;
    public const int EGL_BAD_NATIVE_WINDOW = 0x300B;
    public const int EGL_BAD_SURFACE = 0x300D;
    public const int EGL_CONTEXT_LOST = 0x300E;

    // KeySyms
    public const ulong XK_BackSpace = 0xFF08;
    public const ulong XK_Tab = 0xFF09;
    public const ulong XK_ISO_Left_Tab = 0xFE20;
    public const ulong XK_Return = 0xFF0D;
    public const ulong XK_Escape = 0xFF1B;
    public const ulong XK_Delete = 0xFFFF;
    public const ulong XK_Home = 0xFF50;
    public const ulong XK_Left = 0xFF51;
    public const ulong XK_Up = 0xFF52;
    public const ulong XK_Right = 0xFF53;
    public const ulong XK_Down = 0xFF54;
    public const ulong XK_Page_Up = 0xFF55;
    public const ulong XK_Page_Down = 0xFF56;
    public const ulong XK_End = 0xFF57;
    public const ulong XK_KP_Space = 0xFF80;
    public const ulong XK_KP_Tab = 0xFF89;
    public const ulong XK_KP_Enter = 0xFF8D;
    public const ulong XK_KP_Home = 0xFF95;
    public const ulong XK_KP_Left = 0xFF96;
    public const ulong XK_KP_Up = 0xFF97;
    public const ulong XK_KP_Right = 0xFF98;
    public const ulong XK_KP_Down = 0xFF99;
    public const ulong XK_KP_Page_Up = 0xFF9A;
    public const ulong XK_KP_Page_Down = 0xFF9B;
    public const ulong XK_KP_End = 0xFF9C;
    public const ulong XK_KP_Delete = 0xFF9F;
    public const ulong XK_KP_Multiply = 0xFFAA;
    public const ulong XK_KP_Add = 0xFFAB;
    public const ulong XK_KP_Separator = 0xFFAC;
    public const ulong XK_KP_Subtract = 0xFFAD;
    public const ulong XK_KP_Decimal = 0xFFAE;
    public const ulong XK_KP_Divide = 0xFFAF;
    public const ulong XK_KP_0 = 0xFFB0;
    public const ulong XK_KP_1 = 0xFFB1;
    public const ulong XK_KP_2 = 0xFFB2;
    public const ulong XK_KP_3 = 0xFFB3;
    public const ulong XK_KP_4 = 0xFFB4;
    public const ulong XK_KP_5 = 0xFFB5;
    public const ulong XK_KP_6 = 0xFFB6;
    public const ulong XK_KP_7 = 0xFFB7;
    public const ulong XK_KP_8 = 0xFFB8;
    public const ulong XK_KP_9 = 0xFFB9;
    public const ulong XK_KP_Equal = 0xFFBD;
    public const ulong XK_space = 0x0020;
    public const ulong XK_F1 = 0xFFBE;
    public const ulong XK_F2 = 0xFFBF;
    public const ulong XK_F3 = 0xFFC0;
    public const ulong XK_F4 = 0xFFC1;
    public const ulong XK_F5 = 0xFFC2;
    public const ulong XK_F6 = 0xFFC3;
    public const ulong XK_F7 = 0xFFC4;
    public const ulong XK_F8 = 0xFFC5;
    public const ulong XK_F9 = 0xFFC6;
    public const ulong XK_F10 = 0xFFC7;
    public const ulong XK_F11 = 0xFFC8;
    public const ulong XK_F12 = 0xFFC9;

    public const ulong XK_minus = 0x002D;
    public const ulong XK_underscore = 0x005F;
    public const ulong XK_equal = 0x003D;
    public const ulong XK_plus = 0x002B;
    public const ulong XK_bracketleft = 0x005B;
    public const ulong XK_braceleft = 0x007B;
    public const ulong XK_bracketright = 0x005D;
    public const ulong XK_braceright = 0x007D;
    public const ulong XK_backslash = 0x005C;
    public const ulong XK_bar = 0x007C;
    public const ulong XK_semicolon = 0x003B;
    public const ulong XK_colon = 0x003A;
    public const ulong XK_apostrophe = 0x0027;
    public const ulong XK_quotedbl = 0x0022;
    public const ulong XK_comma = 0x002C;
    public const ulong XK_less = 0x003C;
    public const ulong XK_period = 0x002E;
    public const ulong XK_greater = 0x003E;
    public const ulong XK_slash = 0x002F;
    public const ulong XK_question = 0x003F;
    public const ulong XK_grave = 0x0060;
    public const ulong XK_asciitilde = 0x007E;

    // Linux POSIX locale categories (<locale.h> on glibc & musl)
    public const int LC_CTYPE = 0;
    public const int LC_ALL = 6;

    // XIM (X Input Method) constants
    public const long XIMPreeditPosition = 0x0004L;
    public const long XIMPreeditNothing = 0x0008L;
    public const long XIMStatusNothing = 0x0400L;
    public const string XNInputStyle = "inputStyle";
    public const string XNClientWindow = "clientWindow";
    public const string XNFocusWindow = "focusWindow";
    public const string XNFilterEvents = "filterEvents";
    public const string XNPreeditAttributes = "preeditAttributes";
    public const string XNSpotLocation = "spotLocation";
    public const string XNFontSet = "fontSet";

    // Xutf8LookupString status_return values
    public const int XBufferOverflow = -1;
    public const int XLookupNone = 1;
    public const int XLookupChars = 2;
    public const int XLookupKeySym = 3;
    public const int XLookupBoth = 4;

    // POSIX poll constants
    public const short POLLIN = 0x0001;
    public const short POLLERR = 0x0008;
    public const short POLLHUP = 0x0010;
    public const short POLLNVAL = 0x0020;
    private const int EINTR = 4;

    private static volatile bool s_pollUnavailable;
    private static volatile bool s_xshapeUnavailable;
    private static volatile bool s_xrandrMonitorsUnavailable;

    private enum DynamicLoaderKind
    {
        None = 0,
        NativeLibrary = 1,
        LibC = 2,
        LibDl = 3
    }

    private sealed class LoadedLibraryEntry
    {
        public DynamicLoaderKind Kind;
        public int RefCount;
    }

    private static readonly object s_dlLock = new();
    private static readonly Dictionary<IntPtr, LoadedLibraryEntry> s_loadedLibraries = new();

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct PollFd
    {
        public int fd;
        public short events;
        public short revents;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XVisualInfo
    {
        public IntPtr visual;
        public IntPtr visualid;
        public int screen;
        public int depth;
        public int c_class;
        public UIntPtr red_mask;
        public UIntPtr green_mask;
        public UIntPtr blue_mask;
        public int colormap_size;
        public int bits_per_rgb;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XRectangle
    {
        public short x;
        public short y;
        public ushort width;
        public ushort height;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XErrorEvent
    {
        public int type;
        public IntPtr display;
        public IntPtr resourceid;
        public IntPtr serial;
        public byte error_code;
        public byte request_code;
        public byte minor_code;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate int XErrorHandlerDelegate(IntPtr display, ref XErrorEvent errorEvent);

    [EditorBrowsable(EditorBrowsableState.Never)]
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate IntPtr GlXCreateContextAttribsArbDelegate(
        IntPtr display,
        IntPtr config,
        IntPtr shareContext,
        int direct,
        IntPtr attribList);

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XRRMonitorInfo
    {
        public IntPtr name;
        public int primary;
        public int automatic;
        public int noutput;
        public int x;
        public int y;
        public int width;
        public int height;
        public int mwidth;
        public int mheight;
        public IntPtr outputs;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XRRModeInfo
    {
        public IntPtr id;
        public uint width;
        public uint height;
        public UIntPtr dotClock;
        public uint hSyncStart;
        public uint hSyncEnd;
        public uint hTotal;
        public uint hSkew;
        public uint vSyncStart;
        public uint vSyncEnd;
        public uint vTotal;
        public IntPtr name;
        public uint nameLength;
        public UIntPtr modeFlags;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XRRScreenResources
    {
        public IntPtr timestamp;
        public IntPtr configTimestamp;
        public int ncrtc;
        public IntPtr crtcs;
        public int noutput;
        public IntPtr outputs;
        public int nmode;
        public IntPtr modes;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XRROutputInfo
    {
        public IntPtr timestamp;
        public IntPtr crtc;
        public IntPtr name;
        public int nameLen;
        public UIntPtr mm_width;
        public UIntPtr mm_height;
        public ushort connection;
        public ushort subpixel_order;
        public int ncrtc;
        public IntPtr crtcs;
        public int nclone;
        public IntPtr clones;
        public int nmode;
        public int npreferred;
        public IntPtr modes;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XRRCrtcInfo
    {
        public IntPtr timestamp;
        public int x;
        public int y;
        public uint width;
        public uint height;
        public IntPtr mode;
        public ushort rotation;
        public int noutput;
        public IntPtr outputs;
        public ushort rotations;
        public int npossible;
        public IntPtr possible;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIEventMask
    {
        public int deviceid;
        public int mask_len;
        public IntPtr mask;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIAnyClassInfo
    {
        public int type;
        public int sourceid;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIValuatorClassInfo
    {
        public int type;
        public int sourceid;
        public int number;
        public IntPtr label;
        public double min;
        public double max;
        public double value;
        public int resolution;
        public int mode;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIScrollClassInfo
    {
        public int type;
        public int sourceid;
        public int number;
        public int scroll_type;
        public double increment;
        public int flags;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIDeviceInfo
    {
        public int deviceid;
        public IntPtr name;
        public int use;
        public int attachment;
        public int enabled;
        public int num_classes;
        public IntPtr classes;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIButtonState
    {
        public int mask_len;
        public IntPtr mask;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIValuatorState
    {
        public int mask_len;
        public IntPtr mask;
        public IntPtr values;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIModifierState
    {
        /// <summary>Base modifier or group state (C field <c>base</c>).</summary>
        public int base_mods;
        public int latched;
        public int locked;
        public int effective;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIDeviceEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public int extension;
        public int evtype;
        public IntPtr time;
        public int deviceid;
        public int sourceid;
        public int detail;
        public IntPtr root;
        /// <summary>Target event window (C field <c>Window event</c>).</summary>
        public IntPtr xevent;
        public IntPtr child;
        public double root_x;
        public double root_y;
        public double event_x;
        public double event_y;
        public int flags;
        public XIButtonState buttons;
        public XIValuatorState valuators;
        public XIModifierState mods;
        public XIModifierState group;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIDeviceChangedEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public int extension;
        public int evtype;
        public IntPtr time;
        public int deviceid;
        public int sourceid;
        public int reason;
        public int num_classes;
        public IntPtr classes;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XIEnterEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public int extension;
        public int evtype;
        public IntPtr time;
        public int deviceid;
        public int sourceid;
        public int detail;
        public IntPtr root;
        /// <summary>Target event window (C field <c>Window event</c>).</summary>
        public IntPtr xevent;
        public IntPtr child;
        public double root_x;
        public double root_y;
        public double event_x;
        public double event_y;
        public int mode;
        public int focus;
        public int same_screen;
        public XIButtonState buttons;
        public XIModifierState mods;
        public XIModifierState group;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XGenericEventCookie
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public int extension;
        public int evtype;
        public uint cookie;
        public IntPtr data;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XSetWindowAttributes
    {
        public IntPtr background_pixmap;
        public IntPtr background_pixel;
        public IntPtr border_pixmap;
        public IntPtr border_pixel;
        public int bit_gravity;
        public int win_gravity;
        public int backing_store;
        public IntPtr backing_planes;
        public IntPtr backing_pixel;
        public int save_under;
        public IntPtr event_mask;
        public IntPtr do_not_propagate_mask;
        public int override_redirect;
        public IntPtr colormap;
        public IntPtr cursor;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XWindowAttributes
    {
        public int x;
        public int y;
        public int width;
        public int height;
        public int border_width;
        public int depth;
        public IntPtr visual;
        public IntPtr root;
        public int c_class;
        public int bit_gravity;
        public int win_gravity;
        public int backing_store;
        public IntPtr backing_planes;
        public IntPtr backing_pixel;
        public int save_under;
        public IntPtr colormap;
        public int map_installed;
        public int map_state;
        public IntPtr all_event_masks;
        public IntPtr your_event_mask;
        public IntPtr do_not_propagate_mask;
        public int override_redirect;
        public IntPtr screen;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct MotifWmHints
    {
        public IntPtr flags;
        public IntPtr functions;
        public IntPtr decorations;
        public IntPtr input_mode;
        public IntPtr status;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XPoint
    {
        public short x;
        public short y;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XSizeHints
    {
        public IntPtr flags;
        public int x;
        public int y;
        public int width;
        public int height;
        public int min_width;
        public int min_height;
        public int max_width;
        public int max_height;
        public int width_inc;
        public int height_inc;
        public int min_aspect_x;
        public int min_aspect_y;
        public int max_aspect_x;
        public int max_aspect_y;
        public int base_width;
        public int base_height;
        public int win_gravity;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XAnyEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XKeyEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public IntPtr root;
        public IntPtr subwindow;
        public IntPtr time;
        public int x;
        public int y;
        public int x_root;
        public int y_root;
        public uint state;
        public uint keycode;
        public int same_screen;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XButtonEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public IntPtr root;
        public IntPtr subwindow;
        public IntPtr time;
        public int x;
        public int y;
        public int x_root;
        public int y_root;
        public uint state;
        public uint button;
        public int same_screen;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XMotionEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public IntPtr root;
        public IntPtr subwindow;
        public IntPtr time;
        public int x;
        public int y;
        public int x_root;
        public int y_root;
        public uint state;
        public byte is_hint;
        public int same_screen;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XCrossingEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public IntPtr root;
        public IntPtr subwindow;
        public IntPtr time;
        public int x;
        public int y;
        public int x_root;
        public int y_root;
        public int mode;
        public int detail;
        public int same_screen;
        public int focus;
        public uint state;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XFocusChangeEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public int mode;
        public int detail;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XExposeEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public int x;
        public int y;
        public int width;
        public int height;
        public int count;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XConfigureEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr xevent;
        public IntPtr window;
        public int x;
        public int y;
        public int width;
        public int height;
        public int border_width;
        public IntPtr above;
        public int override_redirect;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XClientMessageEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public IntPtr message_type;
        public int format;
        public IntPtr ptr1;
        public IntPtr ptr2;
        public IntPtr ptr3;
        public IntPtr ptr4;
        public IntPtr ptr5;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XPropertyEvent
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

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XSelectionClearEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
        public IntPtr selection;
        public IntPtr time;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XSelectionRequestEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr owner;
        public IntPtr requestor;
        public IntPtr selection;
        public IntPtr target;
        public IntPtr property;
        public IntPtr time;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XSelectionEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr requestor;
        public IntPtr selection;
        public IntPtr target;
        public IntPtr property;
        public IntPtr time;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Sequential)]
    public struct XEventPad
    {
        public IntPtr p0, p1, p2, p3, p4, p5, p6, p7;
        public IntPtr p8, p9, p10, p11, p12, p13, p14, p15;
        public IntPtr p16, p17, p18, p19, p20, p21, p22, p23;
        public IntPtr p24, p25, p26, p27, p28, p29, p30, p31;
    }

    [EditorBrowsable(EditorBrowsableState.Never)]
    [StructLayout(LayoutKind.Explicit)]
    public struct XEvent
    {
        [FieldOffset(0)] public int type;
        [FieldOffset(0)] public XAnyEvent AnyEvent;
        [FieldOffset(0)] public XKeyEvent KeyEvent;
        [FieldOffset(0)] public XButtonEvent ButtonEvent;
        [FieldOffset(0)] public XMotionEvent MotionEvent;
        [FieldOffset(0)] public XCrossingEvent CrossingEvent;
        [FieldOffset(0)] public XFocusChangeEvent FocusChangeEvent;
        [FieldOffset(0)] public XExposeEvent ExposeEvent;
        [FieldOffset(0)] public XConfigureEvent ConfigureEvent;
        [FieldOffset(0)] public XPropertyEvent PropertyEvent;
        [FieldOffset(0)] public XClientMessageEvent ClientMessageEvent;
        [FieldOffset(0)] public XSelectionClearEvent SelectionClearEvent;
        [FieldOffset(0)] public XSelectionRequestEvent SelectionRequestEvent;
        [FieldOffset(0)] public XSelectionEvent SelectionEvent;
        [FieldOffset(0)] public XGenericEventCookie GenericEventCookie;
        [FieldOffset(0)] public XEventPad Pad;
    }

    // Dynamic shared-library loader: prefers .NET 8+ NativeLibrary, falling back to libc (glibc 2.34+ / musl) then libdl.so.2.
    [DllImport(LibC, EntryPoint = "dlopen", CharSet = CharSet.Ansi)]
    private static extern IntPtr libc_dlopen(string filename, int flags);

    [DllImport(LibC, EntryPoint = "dlsym", CharSet = CharSet.Ansi)]
    private static extern IntPtr libc_dlsym(IntPtr handle, string symbol);

    [DllImport(LibC, EntryPoint = "dlclose")]
    private static extern int libc_dlclose(IntPtr handle);

    [DllImport(LibDl, EntryPoint = "dlopen", CharSet = CharSet.Ansi)]
    private static extern IntPtr libdl_dlopen(string filename, int flags);

    [DllImport(LibDl, EntryPoint = "dlsym", CharSet = CharSet.Ansi)]
    private static extern IntPtr libdl_dlsym(IntPtr handle, string symbol);

    [DllImport(LibDl, EntryPoint = "dlclose")]
    private static extern int libdl_dlclose(IntPtr handle);

    /// <summary>
    /// Dynamically loads a Linux shared library using <c>NativeLibrary.TryLoad</c> on .NET 8+ first
    /// (supporting musl/Alpine and glibc 2.34+ without requiring <c>libdl.so.2</c>), then falling back
    /// to <c>libc</c> and <c>libdl.so.2</c>.
    /// </summary>
    public static IntPtr dlopen(string filename, int flags)
    {
        if (string.IsNullOrEmpty(filename))
            return IntPtr.Zero;

#if NET8_0_OR_GREATER
        try
        {
            if (NativeLibrary.TryLoad(filename, out IntPtr nlHandle) && nlHandle != IntPtr.Zero)
            {
                TrackLibraryHandle(nlHandle, DynamicLoaderKind.NativeLibrary);
                return nlHandle;
            }
        }
        catch
        {
            // Fall through to libc / libdl fallback.
        }
#endif

        try
        {
            IntPtr libcHandle = libc_dlopen(filename, flags);
            if (libcHandle != IntPtr.Zero)
            {
                TrackLibraryHandle(libcHandle, DynamicLoaderKind.LibC);
                return libcHandle;
            }
        }
        catch
        {
            // Older glibc (< 2.34) exports dlopen in libdl.so.2 instead of libc.
        }

        try
        {
            IntPtr libdlHandle = libdl_dlopen(filename, flags);
            if (libdlHandle != IntPtr.Zero)
            {
                TrackLibraryHandle(libdlHandle, DynamicLoaderKind.LibDl);
                return libdlHandle;
            }
        }
        catch
        {
            // Library unavailable on host.
        }

        return IntPtr.Zero;
    }

    /// <summary>
    /// Resolves an exported symbol from a native library handle returned by <see cref="dlopen"/>.
    /// </summary>
    public static IntPtr dlsym(IntPtr handle, string symbol)
    {
        if (handle == IntPtr.Zero || string.IsNullOrEmpty(symbol))
            return IntPtr.Zero;

        DynamicLoaderKind kind = GetTrackedLibraryKind(handle);

#if NET8_0_OR_GREATER
        if (kind == DynamicLoaderKind.NativeLibrary || kind == DynamicLoaderKind.None)
        {
            try
            {
                if (NativeLibrary.TryGetExport(handle, symbol, out IntPtr nlAddress))
                    return nlAddress;
            }
            catch
            {
                if (kind == DynamicLoaderKind.NativeLibrary)
                    return IntPtr.Zero;
            }

            if (kind == DynamicLoaderKind.NativeLibrary)
                return IntPtr.Zero;
        }
#endif

        if (kind == DynamicLoaderKind.LibC || kind == DynamicLoaderKind.None)
        {
            try
            {
                return libc_dlsym(handle, symbol);
            }
            catch
            {
                if (kind == DynamicLoaderKind.LibC)
                    return IntPtr.Zero;
            }
        }

        try
        {
            return libdl_dlsym(handle, symbol);
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    /// <summary>
    /// Closes a native library handle previously opened by <see cref="dlopen"/>.
    /// </summary>
    public static int dlclose(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
            return 0;

        DynamicLoaderKind kind = ReleaseTrackedLibraryHandle(handle);

#if NET8_0_OR_GREATER
        if (kind == DynamicLoaderKind.NativeLibrary)
        {
            try
            {
                NativeLibrary.Free(handle);
                return 0;
            }
            catch
            {
                return -1;
            }
        }
#endif

        if (kind == DynamicLoaderKind.LibC || kind == DynamicLoaderKind.None)
        {
            try
            {
                return libc_dlclose(handle);
            }
            catch
            {
                if (kind == DynamicLoaderKind.LibC)
                    return -1;
            }
        }

        try
        {
            return libdl_dlclose(handle);
        }
        catch
        {
            return -1;
        }
    }

    private static void TrackLibraryHandle(IntPtr handle, DynamicLoaderKind kind)
    {
        lock (s_dlLock)
        {
            if (s_loadedLibraries.TryGetValue(handle, out LoadedLibraryEntry? entry))
            {
                entry.RefCount++;
            }
            else
            {
                s_loadedLibraries[handle] = new LoadedLibraryEntry
                {
                    Kind = kind,
                    RefCount = 1
                };
            }
        }
    }

    private static DynamicLoaderKind GetTrackedLibraryKind(IntPtr handle)
    {
        lock (s_dlLock)
        {
            return s_loadedLibraries.TryGetValue(handle, out LoadedLibraryEntry? entry)
                ? entry.Kind
                : DynamicLoaderKind.None;
        }
    }

    private static DynamicLoaderKind ReleaseTrackedLibraryHandle(IntPtr handle)
    {
        lock (s_dlLock)
        {
            if (!s_loadedLibraries.TryGetValue(handle, out LoadedLibraryEntry? entry))
                return DynamicLoaderKind.None;

            DynamicLoaderKind kind = entry.Kind;
            entry.RefCount--;
            if (entry.RefCount <= 0)
                s_loadedLibraries.Remove(handle);
            return kind;
        }
    }

    // libX11.so.6
    [DllImport(LibX11)]
    public static extern int XInitThreads();

    [DllImport(LibX11, CharSet = CharSet.Ansi)]
    public static extern IntPtr XOpenDisplay(string? displayName);

    [DllImport(LibX11)]
    public static extern int XCloseDisplay(IntPtr display);

    [DllImport(LibX11)]
    public static extern int XDefaultScreen(IntPtr display);

    [DllImport(LibX11)]
    public static extern IntPtr XRootWindow(IntPtr display, int screenNumber);

    [DllImport(LibX11)]
    public static extern int XDisplayWidth(IntPtr display, int screenNumber);

    [DllImport(LibX11)]
    public static extern int XDisplayHeight(IntPtr display, int screenNumber);

    [DllImport(LibX11)]
    public static extern IntPtr XDefaultVisual(IntPtr display, int screenNumber);

    [DllImport(LibX11)]
    public static extern int XDefaultDepth(IntPtr display, int screenNumber);

    [DllImport(LibX11)]
    public static extern int XMatchVisualInfo(IntPtr display, int screen, int depth, int c_class, out XVisualInfo vinfoReturn);

    [DllImport(LibX11)]
    public static extern IntPtr XVisualIDFromVisual(IntPtr visual);

    [DllImport(LibX11)]
    public static extern IntPtr XSetErrorHandler(XErrorHandlerDelegate? handler);

    [DllImport(LibX11)]
    public static extern IntPtr XSetErrorHandler(IntPtr handler);

    [DllImport(LibX11)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XkbSetDetectableAutoRepeat(
        IntPtr display,
        [MarshalAs(UnmanagedType.Bool)] bool detectable,
        [MarshalAs(UnmanagedType.Bool)] out bool supportedReturn);

    [DllImport(LibX11)]
    public static extern IntPtr XCreateColormap(IntPtr display, IntPtr window, IntPtr visual, int alloc);

    [DllImport(LibX11)]
    public static extern int XFreeColormap(IntPtr display, IntPtr colormap);

    [DllImport(LibX11)]
    public static extern IntPtr XCreateWindow(
        IntPtr display,
        IntPtr parent,
        int x,
        int y,
        uint width,
        uint height,
        uint borderWidth,
        int depth,
        uint c_class,
        IntPtr visual,
        UIntPtr valueMask,
        ref XSetWindowAttributes attributes);

    [DllImport(LibX11)]
    public static extern int XDestroyWindow(IntPtr display, IntPtr window);

    [DllImport(LibX11)]
    public static extern int XMapWindow(IntPtr display, IntPtr window);

    [DllImport(LibX11)]
    public static extern int XMapRaised(IntPtr display, IntPtr window);

    [DllImport(LibX11)]
    public static extern int XRaiseWindow(IntPtr display, IntPtr window);

    [DllImport(LibX11)]
    public static extern int XUnmapWindow(IntPtr display, IntPtr window);

    [DllImport(LibX11)]
    public static extern int XIconifyWindow(IntPtr display, IntPtr window, int screenNumber);

    [DllImport(LibX11)]
    public static extern int XMoveWindow(IntPtr display, IntPtr window, int x, int y);

    [DllImport(LibX11)]
    public static extern int XResizeWindow(IntPtr display, IntPtr window, uint width, uint height);

    [DllImport(LibX11)]
    public static extern int XMoveResizeWindow(IntPtr display, IntPtr window, int x, int y, uint width, uint height);

    [DllImport(LibX11)]
    public static extern int XReparentWindow(IntPtr display, IntPtr window, IntPtr parent, int x, int y);

    [DllImport(LibX11)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XTranslateCoordinates(
        IntPtr display,
        IntPtr srcWindow,
        IntPtr destWindow,
        int srcX,
        int srcY,
        out int destX,
        out int destY,
        out IntPtr childReturn);

    [DllImport(LibX11)]
    public static extern int XGetWindowAttributes(IntPtr display, IntPtr window, out XWindowAttributes attributes);

    [DllImport(LibX11, CharSet = CharSet.Ansi)]
    public static extern int XStoreName(IntPtr display, IntPtr window, string windowName);

    [DllImport(LibX11, CharSet = CharSet.Ansi)]
    public static extern IntPtr XInternAtom(IntPtr display, string atomName, [MarshalAs(UnmanagedType.Bool)] bool onlyIfExists);

    [DllImport(LibX11)]
    public static extern IntPtr XGetAtomName(IntPtr display, IntPtr atom);

    [DllImport(LibX11)]
    public static extern int XSetWMProtocols(IntPtr display, IntPtr window, IntPtr[] protocols, int count);

    [DllImport(LibX11)]
    public static extern void XSetWMNormalHints(IntPtr display, IntPtr window, ref XSizeHints hints);

    [DllImport(LibX11)]
    public static extern int XSetTransientForHint(IntPtr display, IntPtr w, IntPtr propWindow);

    [DllImport(LibX11)]
    public static extern int XChangeProperty(
        IntPtr display,
        IntPtr window,
        IntPtr property,
        IntPtr type,
        int format,
        int mode,
        IntPtr data,
        int nelements);

    [DllImport(LibX11)]
    public static extern int XGetWindowProperty(
        IntPtr display,
        IntPtr window,
        IntPtr property,
        IntPtr longOffset,
        IntPtr longLength,
        [MarshalAs(UnmanagedType.Bool)] bool delete,
        IntPtr reqType,
        out IntPtr actualTypeReturn,
        out int actualFormatReturn,
        out IntPtr nitemsReturn,
        out IntPtr bytesAfterReturn,
        out IntPtr propReturn);

    [DllImport(LibX11)]
    public static extern int XDeleteProperty(IntPtr display, IntPtr window, IntPtr property);

    [DllImport(LibX11)]
    public static extern int XSetSelectionOwner(IntPtr display, IntPtr selection, IntPtr owner, IntPtr time);

    [DllImport(LibX11)]
    public static extern IntPtr XGetSelectionOwner(IntPtr display, IntPtr selection);

    [DllImport(LibX11)]
    public static extern int XConvertSelection(
        IntPtr display,
        IntPtr selection,
        IntPtr target,
        IntPtr property,
        IntPtr requestor,
        IntPtr time);

    [DllImport(LibX11)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XCheckTypedWindowEvent(IntPtr display, IntPtr window, int eventType, out XEvent eventReturn);

    [DllImport(LibX11)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XCheckWindowEvent(IntPtr display, IntPtr window, IntPtr eventMask, out XEvent eventReturn);

    [DllImport(LibX11)]
    public static extern int XSendEvent(
        IntPtr display,
        IntPtr window,
        [MarshalAs(UnmanagedType.Bool)] bool propagate,
        IntPtr eventMask,
        ref XEvent eventSend);

    [DllImport(LibX11)]
    public static extern int XQueryTree(
        IntPtr display,
        IntPtr window,
        out IntPtr rootReturn,
        out IntPtr parentReturn,
        out IntPtr childrenReturn,
        out uint numChildrenReturn);

    [DllImport(LibX11)]
    public static extern int XSelectInput(IntPtr display, IntPtr window, IntPtr eventMask);

    [DllImport(LibX11, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XQueryExtension(
        IntPtr display,
        string name,
        out int majorOpcodeReturn,
        out int firstEventReturn,
        out int firstErrorReturn);

    [DllImport(LibX11)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XGetEventData(IntPtr display, ref XGenericEventCookie cookie);

    [DllImport(LibX11)]
    public static extern void XFreeEventData(IntPtr display, ref XGenericEventCookie cookie);

    [DllImport(LibX11)]
    public static extern int XGrabPointer(
        IntPtr display,
        IntPtr grabWindow,
        [MarshalAs(UnmanagedType.Bool)] bool ownerEvents,
        uint eventMask,
        int pointerMode,
        int keyboardMode,
        IntPtr confineTo,
        IntPtr cursor,
        IntPtr time);

    [DllImport(LibX11)]
    public static extern int XChangeActivePointerGrab(
        IntPtr display,
        uint eventMask,
        IntPtr cursor,
        IntPtr time);

    [DllImport(LibX11)]
    public static extern int XUngrabPointer(IntPtr display, IntPtr time);

    [DllImport(LibX11)]
    public static extern int XFlush(IntPtr display);

    [DllImport(LibX11)]
    public static extern int XSync(IntPtr display, [MarshalAs(UnmanagedType.Bool)] bool discard);

    [DllImport(LibX11)]
    public static extern int XPending(IntPtr display);

    [DllImport(LibX11, EntryPoint = "XConnectionNumber")]
    public static extern int XConnectionNumber(IntPtr display);

    [DllImport(LibX11)]
    public static extern int XNextEvent(IntPtr display, out XEvent eventReturn);

    [DllImport(LibX11)]
    public static extern int XPeekEvent(IntPtr display, out XEvent eventReturn);

    [DllImport(LibX11)]
    public static extern IntPtr XCreatePixmap(IntPtr display, IntPtr drawable, uint width, uint height, uint depth);

    [DllImport(LibX11)]
    public static extern int XFreePixmap(IntPtr display, IntPtr pixmap);

    [DllImport(LibX11)]
    public static extern int XSetWindowBackgroundPixmap(IntPtr display, IntPtr window, IntPtr backgroundPixmap);

    [DllImport(LibC, EntryPoint = "poll", SetLastError = true)]
    public static extern int poll(ref PollFd fds, UIntPtr nfds, int timeout);

    [DllImport(LibC, EntryPoint = "setlocale", CharSet = CharSet.Ansi)]
    public static extern IntPtr setlocale(int category, string? locale);

    [DllImport(LibX11)]
    public static extern int XFree(IntPtr data);

    [DllImport(LibX11)]
    public static extern IntPtr XCreateGC(IntPtr display, IntPtr drawable, UIntPtr valueMask, IntPtr values);

    [DllImport(LibX11)]
    public static extern int XFreeGC(IntPtr display, IntPtr gc);

    [DllImport(LibX11)]
    public static extern IntPtr XCreateImage(
        IntPtr display,
        IntPtr visual,
        uint depth,
        int format,
        int offset,
        IntPtr data,
        uint width,
        uint height,
        int bitmapPad,
        int bytesPerLine);

    [DllImport(LibX11)]
    public static extern int XPutImage(
        IntPtr display,
        IntPtr drawable,
        IntPtr gc,
        IntPtr image,
        int srcX,
        int srcY,
        int destX,
        int destY,
        uint width,
        uint height);

    [DllImport(LibX11)]
    public static extern IntPtr XCreateFontCursor(IntPtr display, uint shape);

    [DllImport(LibX11)]
    public static extern int XDefineCursor(IntPtr display, IntPtr window, IntPtr cursor);

    [DllImport(LibX11)]
    public static extern int XFreeCursor(IntPtr display, IntPtr cursor);

    [DllImport(LibX11)]
    public static extern IntPtr XLookupKeysym(ref XKeyEvent keyEvent, int index);

    [DllImport(LibX11)]
    public static extern int XLookupString(ref XKeyEvent keyEvent, byte[] bufferReturn, int bytesBuffer, out IntPtr keysymReturn, IntPtr statusInOut);

    // XIM (X Input Method) P/Invokes
    [DllImport(LibX11, EntryPoint = "XSupportsLocale")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XSupportsLocale();

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XSetLocaleModifiers")]
    public static extern IntPtr XSetLocaleModifiers(string? modifierList);

    [DllImport(LibX11, EntryPoint = "XOpenIM")]
    public static extern IntPtr XOpenIM(IntPtr display, IntPtr rdb, IntPtr resName, IntPtr resClass);

    [DllImport(LibX11, EntryPoint = "XCloseIM")]
    public static extern int XCloseIM(IntPtr im);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XCreateIC", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XCreateIC(
        IntPtr im,
        string name1,
        IntPtr value1,
        string name2,
        IntPtr value2,
        string name3,
        IntPtr value3,
        IntPtr terminator);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XCreateIC", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XCreateIC(
        IntPtr im,
        string name1,
        IntPtr value1,
        string name2,
        IntPtr value2,
        string name3,
        IntPtr value3,
        string name4,
        IntPtr value4,
        IntPtr terminator);

    [DllImport(LibX11, EntryPoint = "XCreateIC", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XCreateIC(
        IntPtr im,
        IntPtr key1,
        IntPtr value1,
        IntPtr key2,
        IntPtr value2,
        IntPtr key3,
        IntPtr value3,
        IntPtr sentinel);

    [DllImport(LibX11, EntryPoint = "XCreateIC", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XCreateIC(
        IntPtr im,
        IntPtr key1,
        IntPtr value1,
        IntPtr key2,
        IntPtr value2,
        IntPtr key3,
        IntPtr value3,
        IntPtr key4,
        IntPtr value4,
        IntPtr sentinel);

    [DllImport(LibX11, EntryPoint = "XDestroyIC")]
    public static extern void XDestroyIC(IntPtr ic);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XCreateFontSet")]
    public static extern IntPtr XCreateFontSet(
        IntPtr display,
        string baseFontNameList,
        out IntPtr missingCharsetListReturn,
        out int missingCharsetCountReturn,
        out IntPtr defStringReturn);

    [DllImport(LibX11, EntryPoint = "XFreeFontSet")]
    public static extern void XFreeFontSet(IntPtr display, IntPtr fontSet);

    [DllImport(LibX11, EntryPoint = "XFreeStringList")]
    public static extern void XFreeStringList(IntPtr list);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XVaCreateNestedList", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XVaCreateNestedList(
        int unused,
        string name1,
        IntPtr value1,
        IntPtr terminator);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XVaCreateNestedList", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XVaCreateNestedList(
        int unused,
        string name1,
        IntPtr value1,
        string name2,
        IntPtr value2,
        IntPtr terminator);

    [DllImport(LibX11, EntryPoint = "XVaCreateNestedList", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XVaCreateNestedList(
        int unused,
        IntPtr key1,
        IntPtr value1,
        IntPtr sentinel);

    [DllImport(LibX11, EntryPoint = "XVaCreateNestedList", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XVaCreateNestedList(
        int unused,
        IntPtr key1,
        IntPtr value1,
        IntPtr key2,
        IntPtr value2,
        IntPtr sentinel);

    /// <summary>
    /// Non-variadic fixed-arity 1-pair wrapper for <c>XVaCreateNestedList(0, key1, value1, sentinel)</c>.
    /// </summary>
    public static IntPtr XVaCreateNestedList(IntPtr key1, IntPtr value1, IntPtr sentinel) =>
        XVaCreateNestedList(0, key1, value1, sentinel);

    /// <summary>
    /// Non-variadic fixed-arity 2-pair wrapper for <c>XVaCreateNestedList(0, key1, value1, key2, value2, sentinel)</c>.
    /// </summary>
    public static IntPtr XVaCreateNestedList(IntPtr key1, IntPtr value1, IntPtr key2, IntPtr value2, IntPtr sentinel) =>
        XVaCreateNestedList(0, key1, value1, key2, value2, sentinel);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XSetICValues", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XSetICValues(
        IntPtr ic,
        string name1,
        IntPtr value1,
        IntPtr terminator);

    [DllImport(LibX11, EntryPoint = "XSetICValues", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XSetICValues(
        IntPtr ic,
        IntPtr key1,
        IntPtr value1,
        IntPtr sentinel);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XGetICValues", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XGetICValues(
        IntPtr ic,
        string name1,
        out IntPtr value1,
        IntPtr terminator);

    [DllImport(LibX11, EntryPoint = "XGetICValues", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XGetICValues(
        IntPtr ic,
        IntPtr key1,
        out IntPtr value1,
        IntPtr sentinel);

    [DllImport(LibX11, EntryPoint = "XSetICFocus")]
    public static extern void XSetICFocus(IntPtr ic);

    [DllImport(LibX11, EntryPoint = "XUnsetICFocus")]
    public static extern void XUnsetICFocus(IntPtr ic);

    [DllImport(LibX11, EntryPoint = "Xutf8ResetIC")]
    public static extern IntPtr Xutf8ResetIC(IntPtr ic);

    [DllImport(LibX11, EntryPoint = "XFilterEvent")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XFilterEvent(ref XEvent ev, IntPtr window);

    [DllImport(LibX11, EntryPoint = "XFilterEvent")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XFilterEvent(IntPtr xevent, IntPtr window);

    [DllImport(LibX11, EntryPoint = "Xutf8LookupString")]
    public static extern int Xutf8LookupString(
        IntPtr ic,
        ref XKeyEvent keyEvent,
        byte[] bufferReturn,
        int bytesBuffer,
        out IntPtr keysymReturn,
        out int statusReturn);

    [DllImport(LibX11)]
    public static extern IntPtr XResourceManagerString(IntPtr display);

    [DllImport(LibX11)]
    public static extern int XQueryPointer(
        IntPtr display,
        IntPtr window,
        out IntPtr rootReturn,
        out IntPtr childReturn,
        out int rootX,
        out int rootY,
        out int winX,
        out int winY,
        out uint maskReturn);

    // libGL.so.1 (GLX + OpenGL)
    [DllImport(LibGl)]
    public static extern IntPtr glXChooseVisual(IntPtr display, int screen, int[] attribList);

    [DllImport(LibGl)]
    public static extern IntPtr glXChooseFBConfig(IntPtr display, int screen, int[]? attribList, out int nelements);

    [DllImport(LibGl)]
    public static extern IntPtr glXGetVisualFromFBConfig(IntPtr display, IntPtr config);

    [DllImport(LibGl)]
    public static extern int glXGetFBConfigAttrib(IntPtr display, IntPtr config, int attribute, out int value);

    [DllImport(LibGl)]
    public static extern IntPtr glXCreateContext(IntPtr display, IntPtr visualInfo, IntPtr shareList, [MarshalAs(UnmanagedType.Bool)] bool direct);

    [DllImport(LibGl)]
    public static extern void glXDestroyContext(IntPtr display, IntPtr context);

    [DllImport(LibGl)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool glXMakeCurrent(IntPtr display, IntPtr drawable, IntPtr context);

    [DllImport(LibGl)]
    public static extern void glXSwapBuffers(IntPtr display, IntPtr drawable);

    [DllImport(LibGl, CharSet = CharSet.Ansi)]
    public static extern IntPtr glXGetProcAddress(string procName);

    [DllImport(LibGl, CharSet = CharSet.Ansi)]
    public static extern IntPtr glXGetProcAddressARB(string procName);

    [DllImport(LibGl)]
    public static extern IntPtr glXQueryExtensionsString(IntPtr display, int screen);

    [DllImport(LibGl)]
    public static extern IntPtr glGetString(uint name);

    [DllImport(LibGl)]
    public static extern void glViewport(int x, int y, int width, int height);

    [DllImport(LibGl)]
    public static extern void glFlush();

    // libEGL.so.1
    [DllImport(LibEgl)]
    public static extern IntPtr eglGetDisplay(IntPtr displayId);

    [DllImport(LibEgl)]
    public static extern int eglInitialize(IntPtr display, out int major, out int minor);

    [DllImport(LibEgl)]
    public static extern int eglTerminate(IntPtr display);

    [DllImport(LibEgl)]
    public static extern int eglBindAPI(int api);

    [DllImport(LibEgl)]
    public static extern int eglChooseConfig(IntPtr display, int[] attribList, [Out] IntPtr[] configs, int configSize, out int numConfig);

    [DllImport(LibEgl)]
    public static extern int eglGetConfigAttrib(IntPtr display, IntPtr config, int attribute, out int value);

    // libXi.so.6 (optional XInput2 2.2+ smooth scroll & high-precision input)
    [DllImport(LibXi)]
    public static extern int XIQueryVersion(IntPtr display, ref int majorVersionInOut, ref int minorVersionInOut);

    [DllImport(LibXi)]
    public static extern int XISelectEvents(IntPtr display, IntPtr window, ref XIEventMask masks, int numMasks);

    [DllImport(LibXi)]
    public static extern int XISelectEvents(IntPtr display, IntPtr window, XIEventMask[] masks, int numMasks);

    [DllImport(LibXi)]
    public static extern IntPtr XIQueryDevice(IntPtr display, int deviceId, out int numDevicesReturn);

    [DllImport(LibXi)]
    public static extern void XIFreeDeviceInfo(IntPtr info);

    /// <summary>
    /// Computes the minimum byte length required for an XInput2 event mask covering <paramref name="ev"/>.
    /// </summary>
    public static int XIMaskLen(int ev) => ev < 0 ? 0 : (ev >> 3) + 1;

    /// <summary>
    /// Sets the bit corresponding to XInput2 event <paramref name="ev"/> in <paramref name="mask"/>.
    /// </summary>
    public static void XISetMask(byte[] mask, int ev)
    {
        if (mask == null || ev < 0)
            return;

        int byteIndex = ev >> 3;
        if ((uint)byteIndex < (uint)mask.Length)
            mask[byteIndex] |= (byte)(1 << (ev & 7));
    }

    /// <summary>
    /// Returns <see langword="true"/> when <paramref name="bit"/> is set in an unmanaged XInput2 mask buffer.
    /// </summary>
    public static bool XIMaskIsSet(IntPtr mask, int maskLen, int bit)
    {
        if (mask == IntPtr.Zero || bit < 0)
            return false;

        int byteIndex = bit >> 3;
        if (byteIndex >= maskLen)
            return false;

        return (Marshal.ReadByte(mask, byteIndex) & (1 << (bit & 7))) != 0;
    }

    // libXcursor.so.1 (optional HiDPI themed cursor support)
    [DllImport(LibXcursor, CharSet = CharSet.Ansi)]
    public static extern IntPtr XcursorLibraryLoadCursor(IntPtr display, string file);

    [DllImport(LibXcursor)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XcursorSetDefaultSize(IntPtr display, int size);

    [DllImport(LibXcursor)]
    public static extern int XcursorGetDefaultSize(IntPtr display);

    // libXext.so.6 (optional XShape extension)
    [DllImport(LibXext)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XShapeQueryExtension(
        IntPtr display,
        out int eventBaseReturn,
        out int errorBaseReturn);

    [DllImport(LibXext)]
    public static extern int XShapeQueryVersion(
        IntPtr display,
        out int majorVersionReturn,
        out int minorVersionReturn);

    [DllImport(LibXext)]
    public static extern void XShapeCombineRectangles(
        IntPtr display,
        IntPtr dest,
        int destKind,
        int xOff,
        int yOff,
        IntPtr rectangles,
        int nRects,
        int op,
        int ordering);

    [DllImport(LibXext)]
    public static extern void XShapeCombineRectangles(
        IntPtr display,
        IntPtr dest,
        int destKind,
        int xOff,
        int yOff,
        XRectangle[] rectangles,
        int nRects,
        int op,
        int ordering);

    [DllImport(LibXext)]
    public static extern void XShapeCombineMask(
        IntPtr display,
        IntPtr dest,
        int destKind,
        int xOff,
        int yOff,
        IntPtr srcPixmap,
        int op);

    // libXrandr.so.2 (optional XRandR 1.2–1.5+ monitor enumeration, mode queries & hotplug)
    [DllImport(LibXrandr)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XRRQueryExtension(
        IntPtr display,
        out int eventBaseReturn,
        out int errorBaseReturn);

    [DllImport(LibXrandr)]
    public static extern int XRRQueryVersion(
        IntPtr display,
        out int majorVersionReturn,
        out int minorVersionReturn);

    [DllImport(LibXrandr)]
    public static extern void XRRSelectInput(IntPtr display, IntPtr window, int mask);

    [DllImport(LibXrandr)]
    public static extern int XRRUpdateConfiguration(ref XEvent ev);

    [DllImport(LibXrandr)]
    public static extern IntPtr XRRGetScreenResourcesCurrent(IntPtr display, IntPtr window);

    [DllImport(LibXrandr)]
    public static extern IntPtr XRRGetScreenResources(IntPtr display, IntPtr window);

    [DllImport(LibXrandr)]
    public static extern void XRRFreeScreenResources(IntPtr resources);

    [DllImport(LibXrandr)]
    public static extern IntPtr XRRGetOutputInfo(IntPtr display, IntPtr resources, IntPtr output);

    [DllImport(LibXrandr)]
    public static extern void XRRFreeOutputInfo(IntPtr outputInfo);

    [DllImport(LibXrandr)]
    public static extern IntPtr XRRGetCrtcInfo(IntPtr display, IntPtr resources, IntPtr crtc);

    [DllImport(LibXrandr)]
    public static extern void XRRFreeCrtcInfo(IntPtr crtcInfo);

    [DllImport(LibXrandr)]
    public static extern IntPtr XRRGetMonitors(
        IntPtr display,
        IntPtr window,
        [MarshalAs(UnmanagedType.Bool)] bool getActive,
        out int nmonitors);

    [DllImport(LibXrandr)]
    public static extern void XRRFreeMonitors(IntPtr monitors);

    [DllImport(LibEgl)]
    public static extern IntPtr eglCreateWindowSurface(IntPtr display, IntPtr config, IntPtr nativeWindow, int[]? attribList);

    [DllImport(LibEgl)]
    public static extern IntPtr eglCreateContext(IntPtr display, IntPtr config, IntPtr shareContext, int[] attribList);

    [DllImport(LibEgl)]
    public static extern int eglMakeCurrent(IntPtr display, IntPtr draw, IntPtr read, IntPtr context);

    [DllImport(LibEgl)]
    public static extern int eglSwapBuffers(IntPtr display, IntPtr surface);

    [DllImport(LibEgl)]
    public static extern int eglSwapInterval(IntPtr display, int interval);

    [DllImport(LibEgl)]
    public static extern int eglDestroySurface(IntPtr display, IntPtr surface);

    [DllImport(LibEgl)]
    public static extern int eglDestroyContext(IntPtr display, IntPtr context);

    [DllImport(LibEgl, CharSet = CharSet.Ansi)]
    public static extern IntPtr eglGetProcAddress(string procName);

    [DllImport(LibEgl)]
    public static extern int eglGetError();

    public static MacKeyModifiers MapModifiers(uint state)
    {
        MacKeyModifiers modifiers = MacKeyModifiers.None;
        if ((state & ShiftMask) != 0) modifiers |= MacKeyModifiers.Shift;
        if ((state & ControlMask) != 0) modifiers |= MacKeyModifiers.Control;
        if ((state & Mod1Mask) != 0) modifiers |= MacKeyModifiers.Alt;
        if ((state & Mod4Mask) != 0) modifiers |= MacKeyModifiers.Meta;
        return modifiers;
    }

    public static MacKey MapKeySym(ulong keySym)
    {
        if (keySym >= 'a' && keySym <= 'z')
            return (MacKey)((int)MacKey.A + (int)(keySym - 'a'));
        if (keySym >= 'A' && keySym <= 'Z')
            return (MacKey)((int)MacKey.A + (int)(keySym - 'A'));
        if (keySym >= '0' && keySym <= '9')
            return (MacKey)((int)MacKey.D0 + (int)(keySym - '0'));
        if (keySym >= XK_KP_0 && keySym <= XK_KP_9)
            return (MacKey)((int)MacKey.D0 + (int)(keySym - XK_KP_0));
        if (keySym >= XK_F1 && keySym <= XK_F12)
            return (MacKey)((int)MacKey.F1 + (int)(keySym - XK_F1));

        return keySym switch
        {
            XK_BackSpace => MacKey.Backspace,
            XK_Tab or XK_ISO_Left_Tab or XK_KP_Tab => MacKey.Tab,
            XK_Return or XK_KP_Enter => MacKey.Enter,
            XK_Escape => MacKey.Escape,
            XK_space or XK_KP_Space => MacKey.Space,
            XK_Left or XK_KP_Left => MacKey.Left,
            XK_Up or XK_KP_Up => MacKey.Up,
            XK_Right or XK_KP_Right => MacKey.Right,
            XK_Down or XK_KP_Down => MacKey.Down,
            XK_Delete or XK_KP_Delete => MacKey.Delete,
            XK_Home or XK_KP_Home => MacKey.Home,
            XK_End or XK_KP_End => MacKey.End,
            XK_Page_Up or XK_KP_Page_Up => MacKey.PageUp,
            XK_Page_Down or XK_KP_Page_Down => MacKey.PageDown,
            XK_minus or XK_underscore or XK_KP_Subtract => MacKey.Minus,
            XK_equal or XK_plus or XK_KP_Add or XK_KP_Equal => MacKey.Equal,
            XK_KP_Multiply => MacKey.D8,
            XK_bracketleft or XK_braceleft => MacKey.LeftBracket,
            XK_bracketright or XK_braceright => MacKey.RightBracket,
            XK_backslash or XK_bar => MacKey.Backslash,
            XK_semicolon or XK_colon => MacKey.Semicolon,
            XK_apostrophe or XK_quotedbl => MacKey.Quote,
            XK_comma or XK_less or XK_KP_Separator => MacKey.Comma,
            XK_period or XK_greater or XK_KP_Decimal => MacKey.Period,
            XK_slash or XK_question or XK_KP_Divide => MacKey.Slash,
            XK_grave or XK_asciitilde => MacKey.Grave,
            _ => MacKey.Unknown
        };
    }

    /// <summary>
    /// Waits up to <paramref name="timeoutMs"/> milliseconds for the X11 display socket to become readable
    /// via <c>poll(2)</c>, retrying cleanly on <c>EINTR</c> with the remaining timeout. Returns
    /// <see langword="false"/> on <c>POLLHUP</c>/<c>POLLERR</c>/<c>POLLNVAL</c>, socket errors, or when
    /// <c>poll</c> is unavailable so callers fall back to sleeping instead of spinning at 100% CPU.
    /// </summary>
    public static bool TryWaitForDisplayEvent(IntPtr display, int timeoutMs)
    {
        if (s_pollUnavailable || !PlatformInfo.IsLinux || display == IntPtr.Zero || timeoutMs <= 0)
            return false;

        try
        {
            int fd = XConnectionNumber(display);
            if (fd < 0)
                return false;

            long startTicks = Stopwatch.GetTimestamp();
            double ticksPerMs = Stopwatch.Frequency / 1000.0;
            int remainingMs = timeoutMs;

            while (remainingMs > 0)
            {
                var pfd = new PollFd
                {
                    fd = fd,
                    events = POLLIN,
                    revents = 0
                };

                int result = poll(ref pfd, new UIntPtr(1u), remainingMs);
                if (result == 0)
                    return true;

                if (result > 0)
                {
                    if ((pfd.revents & (POLLHUP | POLLERR | POLLNVAL)) != 0)
                        return false;

                    return true;
                }

                int errno = Marshal.GetLastWin32Error();
                if (errno != EINTR)
                    return false;

                if (ticksPerMs <= 0.0)
                    return true;

                double elapsedMs = (Stopwatch.GetTimestamp() - startTicks) / ticksPerMs;
                remainingMs = timeoutMs - (int)elapsedMs;
            }

            return true;
        }
        catch (DllNotFoundException)
        {
            s_pollUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_pollUnavailable = true;
            return false;
        }
        catch
        {
            return false;
        }
    }

    public static uint MapCursorShape(MacCursorType cursor) => cursor switch
    {
        MacCursorType.Hand => XC_hand2,
        MacCursorType.IBeam => XC_xterm,
        MacCursorType.ResizeHorizontal => XC_sb_h_double_arrow,
        MacCursorType.ResizeVertical => XC_sb_v_double_arrow,
        MacCursorType.ResizeNwSe => XC_top_left_corner,
        MacCursorType.ResizeNeSw => XC_top_right_corner,
        _ => XC_left_ptr
    };

    public static int MapHitTestToMoveResizeDirection(MacHitTestResult hit) => hit switch
    {
        MacHitTestResult.Caption => _NET_WM_MOVERESIZE_MOVE,
        MacHitTestResult.ResizeLeft => _NET_WM_MOVERESIZE_SIZE_LEFT,
        MacHitTestResult.ResizeRight => _NET_WM_MOVERESIZE_SIZE_RIGHT,
        MacHitTestResult.ResizeTop => _NET_WM_MOVERESIZE_SIZE_TOP,
        MacHitTestResult.ResizeBottom => _NET_WM_MOVERESIZE_SIZE_BOTTOM,
        MacHitTestResult.ResizeTopLeft => _NET_WM_MOVERESIZE_SIZE_TOPLEFT,
        MacHitTestResult.ResizeTopRight => _NET_WM_MOVERESIZE_SIZE_TOPRIGHT,
        MacHitTestResult.ResizeBottomLeft => _NET_WM_MOVERESIZE_SIZE_BOTTOMLEFT,
        MacHitTestResult.ResizeBottomRight => _NET_WM_MOVERESIZE_SIZE_BOTTOMRIGHT,
        _ => -1
    };

    public static float QueryDpiScale(IntPtr display)
    {
        string? gdkScale = Environment.GetEnvironmentVariable("GDK_SCALE");
        if (!string.IsNullOrWhiteSpace(gdkScale) &&
            float.TryParse(gdkScale, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float envScale) &&
            envScale >= 0.5f && envScale <= 4f)
        {
            return envScale;
        }

        string? qtScale = Environment.GetEnvironmentVariable("QT_SCALE_FACTOR");
        if (!string.IsNullOrWhiteSpace(qtScale) &&
            float.TryParse(qtScale, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float qtEnvScale) &&
            qtEnvScale >= 0.5f && qtEnvScale <= 4f)
        {
            return qtEnvScale;
        }

        if (display != IntPtr.Zero)
        {
            try
            {
                IntPtr resPtr = XResourceManagerString(display);
                if (resPtr != IntPtr.Zero)
                {
                    string? resources = Marshal.PtrToStringAnsi(resPtr);
                    if (!string.IsNullOrEmpty(resources))
                    {
                        string[] lines = resources!.Split('\n');
                        foreach (string line in lines)
                        {
                            int idx = line.IndexOf("Xft.dpi:", StringComparison.OrdinalIgnoreCase);
                            if (idx >= 0)
                            {
                                string valStr = line.Substring(idx + "Xft.dpi:".Length).Trim();
                                if (float.TryParse(valStr, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float dpi) &&
                                    dpi >= 72f && dpi <= 480f)
                                {
                                    return dpi / 96f;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore resource query failure.
            }
        }

        return 1f;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int XrrQueryExtensionDelegate(IntPtr display, out int eventBase, out int errorBase);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate IntPtr XrrGetScreenInfoDelegate(IntPtr display, IntPtr rootWindow);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate short XrrConfigCurrentRateDelegate(IntPtr config);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void XrrFreeScreenConfigInfoDelegate(IntPtr config);

    /// <summary>
    /// Safely queries the active X11 display refresh rate in Hz via dynamically loaded <c>libXrandr.so.2</c>
    /// (clamped to <c>[24 .. 1000]</c> Hz, falling back to <c>60</c> Hz when XRandR is unavailable).
    /// </summary>
    public static int QueryDisplayRefreshRate(IntPtr display)
    {
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero)
            return 60;

        IntPtr libHandle = IntPtr.Zero;
        IntPtr config = IntPtr.Zero;
        XrrFreeScreenConfigInfoDelegate? freeConfig = null;
        try
        {
            libHandle = dlopen(LibXrandr, RTLD_LAZY | RTLD_LOCAL);
            if (libHandle == IntPtr.Zero)
                return 60;

            IntPtr queryExtSym = dlsym(libHandle, "XRRQueryExtension");
            IntPtr getInfoSym = dlsym(libHandle, "XRRGetScreenInfo");
            IntPtr currentRateSym = dlsym(libHandle, "XRRConfigCurrentRate");
            IntPtr freeInfoSym = dlsym(libHandle, "XRRFreeScreenConfigInfo");
            if (queryExtSym == IntPtr.Zero ||
                getInfoSym == IntPtr.Zero ||
                currentRateSym == IntPtr.Zero ||
                freeInfoSym == IntPtr.Zero)
            {
                return 60;
            }

            var queryExtension = Marshal.GetDelegateForFunctionPointer<XrrQueryExtensionDelegate>(queryExtSym);
            if (queryExtension(display, out _, out _) == 0)
                return 60;

            int screen = XDefaultScreen(display);
            IntPtr root = XRootWindow(display, screen);
            if (root == IntPtr.Zero)
                return 60;

            var getScreenInfo = Marshal.GetDelegateForFunctionPointer<XrrGetScreenInfoDelegate>(getInfoSym);
            var getCurrentRate = Marshal.GetDelegateForFunctionPointer<XrrConfigCurrentRateDelegate>(currentRateSym);
            freeConfig = Marshal.GetDelegateForFunctionPointer<XrrFreeScreenConfigInfoDelegate>(freeInfoSym);

            config = getScreenInfo(display, root);
            if (config == IntPtr.Zero)
                return 60;

            short rate = getCurrentRate(config);
            if (rate >= 24 && rate <= 1000)
                return MathHelper.Clamp((int)rate, 24, 1000);
        }
        catch
        {
            // Fall back safely to 60 Hz when XRandR is unavailable or headless.
        }
        finally
        {
            if (config != IntPtr.Zero && freeConfig != null)
            {
                try { freeConfig(config); } catch { }
            }

            if (libHandle != IntPtr.Zero)
            {
                try { dlclose(libHandle); } catch { }
            }
        }

        return 60;
    }

    /// <summary>
    /// Writes a UTF-8 string property (such as <c>_NET_WM_NAME</c> or <c>_NET_WM_ICON_NAME</c>) onto an X11 window.
    /// </summary>
    public static bool TrySetUtf8Property(
        IntPtr display,
        IntPtr window,
        IntPtr propertyAtom,
        IntPtr utf8TypeAtom,
        string? value)
    {
        if (!PlatformInfo.IsLinux ||
            display == IntPtr.Zero ||
            window == IntPtr.Zero ||
            propertyAtom == IntPtr.Zero ||
            utf8TypeAtom == IntPtr.Zero)
        {
            return false;
        }

        byte[] bytes = string.IsNullOrEmpty(value) ? Array.Empty<byte>() : Encoding.UTF8.GetBytes(value!);
        IntPtr mem = IntPtr.Zero;
        try
        {
            if (bytes.Length > 0)
            {
                mem = Marshal.AllocHGlobal(bytes.Length);
                Marshal.Copy(bytes, 0, mem, bytes.Length);
            }

            XChangeProperty(
                display,
                window,
                propertyAtom,
                utf8TypeAtom,
                8,
                PropModeReplace,
                mem,
                bytes.Length);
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

    /// <summary>
    /// Checks whether an EWMH compositing manager owns <c>_NET_WM_CM_S{screen}</c> on the specified X11 display.
    /// </summary>
    public static bool IsCompositorRunning(IntPtr display, int screen)
    {
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero || screen < 0)
            return false;

        try
        {
            string atomName = "_NET_WM_CM_S" + screen.ToString(System.Globalization.CultureInfo.InvariantCulture);
            IntPtr cmAtom = XInternAtom(display, atomName, false);
            if (cmAtom == IntPtr.Zero)
                return false;

            return XGetSelectionOwner(display, cmAtom) != IntPtr.Zero;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Resolves the symbolic name of an X11 atom via <c>XGetAtomName</c> and frees the returned string safely.
    /// </summary>
    public static string? TryGetAtomName(IntPtr display, IntPtr atom)
    {
        if (!PlatformInfo.IsLinux || display == IntPtr.Zero || atom == IntPtr.Zero)
            return null;

        IntPtr namePtr = IntPtr.Zero;
        try
        {
            namePtr = XGetAtomName(display, atom);
            return namePtr != IntPtr.Zero ? Marshal.PtrToStringAnsi(namePtr) : null;
        }
        catch
        {
            return null;
        }
        finally
        {
            if (namePtr != IntPtr.Zero)
            {
                try { XFree(namePtr); } catch { }
            }
        }
    }

    /// <summary>
    /// Applies an empty <c>ShapeInput</c> region via <c>libXext.so.6</c> so an overlay window is click-through.
    /// Safely returns <see langword="false"/> if <c>libXext.so.6</c> is unavailable.
    /// </summary>
    public static bool TrySetClickThroughInputShape(IntPtr display, IntPtr window)
    {
        if (!PlatformInfo.IsLinux || s_xshapeUnavailable || display == IntPtr.Zero || window == IntPtr.Zero)
            return false;

        try
        {
            XShapeCombineRectangles(display, window, ShapeInput, 0, 0, IntPtr.Zero, 0, ShapeSet, YXBanded);
            return true;
        }
        catch (DllNotFoundException)
        {
            s_xshapeUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_xshapeUnavailable = true;
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Restores the full default <c>ShapeInput</c> region on an X11 window via <c>XShapeCombineMask(..., None, ShapeSet)</c>,
    /// disabling click-through input transparency. Safely returns <see langword="false"/> if <c>libXext.so.6</c> is unavailable.
    /// </summary>
    public static bool TryRestoreFullInputShape(IntPtr display, IntPtr window)
    {
        if (!PlatformInfo.IsLinux || s_xshapeUnavailable || display == IntPtr.Zero || window == IntPtr.Zero)
            return false;

        try
        {
            XShapeCombineMask(display, window, ShapeInput, 0, 0, IntPtr.Zero, ShapeSet);
            return true;
        }
        catch (DllNotFoundException)
        {
            s_xshapeUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_xshapeUnavailable = true;
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Toggles click-through input shape on an X11 window via the XShape extension.
    /// </summary>
    public static bool TrySetClickThrough(IntPtr display, IntPtr window, bool clickThrough) =>
        clickThrough
            ? TrySetClickThroughInputShape(display, window)
            : TryRestoreFullInputShape(display, window);

    /// <summary>
    /// Queries the negotiated XRandR extension version on <paramref name="display"/> via
    /// <c>XRRQueryExtension</c> and <c>XRRQueryVersion</c>.
    /// Safely returns <see langword="false"/> when <c>libXrandr.so.2</c> or the XRandR extension is unavailable.
    /// </summary>
    public static bool TryQueryRandRVersion(IntPtr display, out int majorVersion, out int minorVersion)
    {
        majorVersion = 0;
        minorVersion = 0;

        if (!PlatformInfo.IsLinux || s_xrandrMonitorsUnavailable || display == IntPtr.Zero)
            return false;

        try
        {
            if (!XRRQueryExtension(display, out _, out _))
                return false;

            if (XRRQueryVersion(display, out majorVersion, out minorVersion) == 0)
            {
                majorVersion = 0;
                minorVersion = 0;
                return false;
            }

            return true;
        }
        catch (DllNotFoundException)
        {
            s_xrandrMonitorsUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_xrandrMonitorsUnavailable = true;
            return false;
        }
        catch
        {
            majorVersion = 0;
            minorVersion = 0;
            return false;
        }
    }

    /// <summary>
    /// Returns <see langword="true"/> when the X server advertises XRandR 1.5 or newer (required before
    /// calling <c>XRRGetMonitors</c> so older RandR 1.2–1.4 / Xvfb / VNC servers never fail with <c>BadRequest</c>).
    /// </summary>
    public static bool SupportsRandRMonitors(IntPtr display)
    {
        return TryQueryRandRVersion(display, out int major, out int minor) &&
               (major > 1 || (major == 1 && minor >= 5));
    }

    /// <summary>
    /// Enumerates active per-monitor geometry bounds via XRandR 1.5 (<c>XRRGetMonitors</c>).
    /// Safely returns <see langword="false"/> when <c>libXrandr.so.2</c> or XRandR 1.5 is unavailable.
    /// </summary>
    public static bool TryQueryMonitors(
        IntPtr display,
        IntPtr rootWindow,
        out MacRect[] monitors,
        out int primaryIndex)
    {
        return TryQueryMonitors(display, rootWindow, out monitors, out _, out primaryIndex);
    }

    /// <summary>
    /// Enumerates active per-monitor geometry bounds and symbolic output names via XRandR 1.5 (<c>XRRGetMonitors</c>).
    /// Safely returns <see langword="false"/> when <c>libXrandr.so.2</c> or XRandR 1.5 is unavailable.
    /// </summary>
    public static bool TryQueryMonitors(
        IntPtr display,
        IntPtr rootWindow,
        out MacRect[] monitors,
        out string[] names,
        out int primaryIndex)
    {
        monitors = Array.Empty<MacRect>();
        names = Array.Empty<string>();
        primaryIndex = -1;

        if (!PlatformInfo.IsLinux || s_xrandrMonitorsUnavailable || display == IntPtr.Zero || rootWindow == IntPtr.Zero)
            return false;

        if (!SupportsRandRMonitors(display))
            return false;

        IntPtr ptr = IntPtr.Zero;
        try
        {
            ptr = XRRGetMonitors(display, rootWindow, getActive: true, out int count);
            if (ptr == IntPtr.Zero || count <= 0)
                return false;

            int safeCount = Math.Min(count, 64);
            int stride = Marshal.SizeOf<XRRMonitorInfo>();
            var list = new List<MacRect>(safeCount);
            var nameList = new List<string>(safeCount);
            int resolvedPrimary = -1;

            for (int i = 0; i < safeCount; i++)
            {
                IntPtr itemPtr = IntPtr.Add(ptr, i * stride);
                XRRMonitorInfo info = Marshal.PtrToStructure<XRRMonitorInfo>(itemPtr);
                if (info.width <= 0 || info.height <= 0)
                    continue;

                if (info.primary != 0 && resolvedPrimary < 0)
                    resolvedPrimary = list.Count;

                list.Add(new MacRect(info.x, info.y, info.width, info.height));
                string? atomName = TryGetAtomName(display, info.name);
                nameList.Add(!string.IsNullOrWhiteSpace(atomName)
                    ? atomName!
                    : "Display " + list.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            if (list.Count == 0)
                return false;

            monitors = list.ToArray();
            names = nameList.ToArray();
            primaryIndex = resolvedPrimary >= 0 ? resolvedPrimary : 0;
            return true;
        }
        catch (DllNotFoundException)
        {
            s_xrandrMonitorsUnavailable = true;
            return false;
        }
        catch (EntryPointNotFoundException)
        {
            s_xrandrMonitorsUnavailable = true;
            return false;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (ptr != IntPtr.Zero)
            {
                try { XRRFreeMonitors(ptr); } catch { }
            }
        }
    }
}
