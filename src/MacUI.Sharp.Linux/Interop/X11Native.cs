using System.Runtime.InteropServices;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Linux;

/// <summary>
/// Linux X11, GLX, EGL, and dynamic loader (libdl) P/Invoke declarations.
/// Compatible with .NET Framework 4.8 and .NET 8-11.
/// </summary>
public static class X11Native
{
    public const string LibX11 = "libX11.so.6";
    public const string LibGl = "libGL.so.1";
    public const string LibEgl = "libEGL.so.1";
    public const string LibXrandr = "libXrandr.so.2";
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
    public const long ExposureMask = 1L << 15;
    public const long StructureNotifyMask = 1L << 17;
    public const long SubstructureRedirectMask = 1L << 20;
    public const long SubstructureNotifyMask = 1L << 19;
    public const long FocusChangeMask = 1L << 21;
    public const long PropertyChangeMask = 1L << 22;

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
    public const int ConfigureNotify = 22;
    public const int SelectionClear = 29;
    public const int SelectionRequest = 30;
    public const int SelectionNotify = 31;
    public const int ClientMessage = 33;

    // Selection & Predefined Atoms
    public const long CurrentTime = 0L;
    public const int XA_ATOM = 4;
    public const int XA_CARDINAL = 6;
    public const int XA_STRING = 31;

    // X11 Modifier Masks
    public const uint ShiftMask = 1u << 0;
    public const uint ControlMask = 1u << 2;
    public const uint Mod1Mask = 1u << 3; // Alt
    public const uint Mod4Mask = 1u << 6; // Super / Meta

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

    // XSizeHints flags
    public const long PMinSize = 1L << 4;
    public const long PMaxSize = 1L << 5;

    // OpenGL / GLX constants
    public const uint GL_VENDOR = 0x1F00;
    public const uint GL_RENDERER = 0x1F01;
    public const uint GL_VERSION = 0x1F02;

    public const int GLX_RGBA = 4;
    public const int GLX_DOUBLEBUFFER = 5;
    public const int GLX_RED_SIZE = 8;
    public const int GLX_GREEN_SIZE = 9;
    public const int GLX_BLUE_SIZE = 10;
    public const int GLX_ALPHA_SIZE = 11;
    public const int GLX_DEPTH_SIZE = 12;
    public const int GLX_STENCIL_SIZE = 13;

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

    // KeySyms
    public const ulong XK_BackSpace = 0xFF08;
    public const ulong XK_Tab = 0xFF09;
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
    public const ulong XK_KP_Enter = 0xFF8D;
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

    // XIM (X Input Method) constants
    public const long XIMPreeditNothing = 0x0008L;
    public const long XIMStatusNothing = 0x0400L;
    public const string XNInputStyle = "inputStyle";
    public const string XNClientWindow = "clientWindow";
    public const string XNFocusWindow = "focusWindow";
    public const string XNPreeditAttributes = "preeditAttributes";
    public const string XNSpotLocation = "spotLocation";

    // Xutf8LookupString status_return values
    public const int XBufferOverflow = -1;
    public const int XLookupNone = 1;
    public const int XLookupChars = 2;
    public const int XLookupKeySym = 3;
    public const int XLookupBoth = 4;

    // POSIX poll constants
    public const short POLLIN = 0x0001;

    private static volatile bool s_pollUnavailable;

    [StructLayout(LayoutKind.Sequential)]
    public struct PollFd
    {
        public int fd;
        public short events;
        public short revents;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XVisualInfo
    {
        public IntPtr visual;
        public IntPtr visualid;
        public int screen;
        public int depth;
        public int c_class;
        public ulong red_mask;
        public ulong green_mask;
        public ulong blue_mask;
        public int colormap_size;
        public int bits_per_rgb;
    }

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

    [StructLayout(LayoutKind.Sequential)]
    public struct MotifWmHints
    {
        public IntPtr flags;
        public IntPtr functions;
        public IntPtr decorations;
        public IntPtr input_mode;
        public IntPtr status;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct XPoint
    {
        public short x;
        public short y;
    }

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

    [StructLayout(LayoutKind.Sequential)]
    public struct XAnyEvent
    {
        public int type;
        public IntPtr serial;
        public int send_event;
        public IntPtr display;
        public IntPtr window;
    }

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

    [StructLayout(LayoutKind.Sequential)]
    public struct XEventPad
    {
        public IntPtr p0, p1, p2, p3, p4, p5, p6, p7;
        public IntPtr p8, p9, p10, p11, p12, p13, p14, p15;
        public IntPtr p16, p17, p18, p19, p20, p21, p22, p23;
        public IntPtr p24, p25, p26, p27, p28, p29, p30, p31;
    }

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
        [FieldOffset(0)] public XClientMessageEvent ClientMessageEvent;
        [FieldOffset(0)] public XSelectionClearEvent SelectionClearEvent;
        [FieldOffset(0)] public XSelectionRequestEvent SelectionRequestEvent;
        [FieldOffset(0)] public XSelectionEvent SelectionEvent;
        [FieldOffset(0)] public XEventPad Pad;
    }

    // libdl.so.2
    [DllImport(LibDl, CharSet = CharSet.Ansi)]
    public static extern IntPtr dlopen(string filename, int flags);

    [DllImport(LibDl, CharSet = CharSet.Ansi)]
    public static extern IntPtr dlsym(IntPtr handle, string symbol);

    [DllImport(LibDl)]
    public static extern int dlclose(IntPtr handle);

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
    public static extern int XSendEvent(
        IntPtr display,
        IntPtr window,
        [MarshalAs(UnmanagedType.Bool)] bool propagate,
        IntPtr eventMask,
        ref XEvent eventSend);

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

    [DllImport(LibC, EntryPoint = "poll", SetLastError = true)]
    public static extern int poll(ref PollFd fds, UIntPtr nfds, int timeout);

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
    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XSetLocaleModifiers")]
    public static extern IntPtr XSetLocaleModifiers(string modifierList);

    [DllImport(LibX11, EntryPoint = "XOpenIM")]
    public static extern IntPtr XOpenIM(IntPtr display, IntPtr rdb, IntPtr resName, IntPtr resClass);

    [DllImport(LibX11, EntryPoint = "XCloseIM")]
    public static extern int XCloseIM(IntPtr im);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XCreateIC")]
    public static extern IntPtr XCreateIC(
        IntPtr im,
        string name1,
        IntPtr value1,
        string name2,
        IntPtr value2,
        string name3,
        IntPtr value3,
        IntPtr terminator);

    [DllImport(LibX11, EntryPoint = "XDestroyIC")]
    public static extern void XDestroyIC(IntPtr ic);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XVaCreateNestedList", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XVaCreateNestedList(
        int unused,
        string name1,
        IntPtr value1,
        IntPtr terminator);

    [DllImport(LibX11, CharSet = CharSet.Ansi, EntryPoint = "XSetICValues", CallingConvention = CallingConvention.Cdecl)]
    public static extern IntPtr XSetICValues(
        IntPtr ic,
        string name1,
        IntPtr value1,
        IntPtr terminator);

    [DllImport(LibX11, EntryPoint = "XSetICFocus")]
    public static extern void XSetICFocus(IntPtr ic);

    [DllImport(LibX11, EntryPoint = "XUnsetICFocus")]
    public static extern void XUnsetICFocus(IntPtr ic);

    [DllImport(LibX11, EntryPoint = "XFilterEvent")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool XFilterEvent(ref XEvent ev, IntPtr window);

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
        if (keySym >= XK_F1 && keySym <= XK_F12)
            return (MacKey)((int)MacKey.F1 + (int)(keySym - XK_F1));

        return keySym switch
        {
            XK_BackSpace => MacKey.Backspace,
            XK_Tab => MacKey.Tab,
            XK_Return or XK_KP_Enter => MacKey.Enter,
            XK_Escape => MacKey.Escape,
            XK_space => MacKey.Space,
            XK_Left => MacKey.Left,
            XK_Up => MacKey.Up,
            XK_Right => MacKey.Right,
            XK_Down => MacKey.Down,
            XK_Delete => MacKey.Delete,
            XK_Home => MacKey.Home,
            XK_End => MacKey.End,
            XK_Page_Up => MacKey.PageUp,
            XK_Page_Down => MacKey.PageDown,
            XK_minus or XK_underscore => MacKey.Minus,
            XK_equal or XK_plus => MacKey.Equal,
            XK_bracketleft or XK_braceleft => MacKey.LeftBracket,
            XK_bracketright or XK_braceright => MacKey.RightBracket,
            XK_backslash or XK_bar => MacKey.Backslash,
            XK_semicolon or XK_colon => MacKey.Semicolon,
            XK_apostrophe or XK_quotedbl => MacKey.Quote,
            XK_comma or XK_less => MacKey.Comma,
            XK_period or XK_greater => MacKey.Period,
            XK_slash or XK_question => MacKey.Slash,
            XK_grave or XK_asciitilde => MacKey.Grave,
            _ => MacKey.Unknown
        };
    }

    /// <summary>
    /// Waits up to <paramref name="timeoutMs"/> milliseconds for the X11 display socket to become readable
    /// via <c>poll(2)</c>. Returns <see langword="false"/> if <c>poll</c> is unavailable so callers can fall back to <c>Thread.Sleep</c>.
    /// </summary>
    public static bool TryWaitForDisplayEvent(IntPtr display, int timeoutMs)
    {
        if (s_pollUnavailable || display == IntPtr.Zero || timeoutMs <= 0)
            return false;

        try
        {
            int fd = XConnectionNumber(display);
            if (fd < 0)
                return false;

            var pfd = new PollFd
            {
                fd = fd,
                events = POLLIN,
                revents = 0
            };
            poll(ref pfd, new UIntPtr(1u), timeoutMs);
            return true;
        }
        catch
        {
            s_pollUnavailable = true;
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
}
