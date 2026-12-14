using System.Threading;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Built-in SF Symbols-inspired geometric vector icon identifiers for MacUI.Sharp controls.
/// Values 0..19 are preserved verbatim for binary and source compatibility.
/// </summary>
public enum MacIconGlyph
{
    // --- Core / Original (0..19 — preserved verbatim) ---
    None = 0,
    Overview = 1,
    Sparkles = 2,
    Sliders = 3,
    Layers = 4,
    Bell = 5,
    Search = 6,
    Sun = 7,
    Moon = 8,
    Settings = 9,
    Folder = 10,
    Check = 11,
    Close = 12,
    Plus = 13,
    Minus = 14,
    ChevronRight = 15,
    Info = 16,
    Warning = 17,
    Shield = 18,
    Palette = 19,

    // --- Navigation & Arrows ---
    ChevronLeft,
    ChevronUp,
    ChevronDown,
    ChevronsLeft,
    ChevronsRight,
    ChevronsUpDown,
    ArrowLeft,
    ArrowRight,
    ArrowUp,
    ArrowDown,
    ArrowUpRight,
    ArrowDownLeft,
    ArrowUpDown,
    ArrowLeftRight,
    CornerDownLeft,
    CornerUpRight,
    Home,
    Compass,
    Map,
    MapPin,
    Navigation,
    Menu,
    MoreHorizontal,
    MoreVertical,
    ExternalLink,
    LogIn,
    LogOut,
    SidebarLeft,
    SidebarRight,
    PanelTop,
    PanelBottom,
    Maximize,
    Minimize,
    Expand,
    Shrink,

    // --- Files & Folders ---
    File,
    FileText,
    FileCode,
    FileImage,
    FileVideo,
    FileAudio,
    FileArchive,
    FilePdf,
    FileSpreadsheet,
    FilePlus,
    FileCheck,
    FileX,
    FileSearch,
    FolderOpen,
    FolderPlus,
    FolderMinus,
    FolderCheck,
    FolderSearch,
    FolderTree,
    Archive,
    Inbox,
    HardDrive,
    Save,
    SaveAll,
    Download,
    Upload,
    Import,
    Export,
    Paperclip,
    Clipboard,
    ClipboardCopy,
    ClipboardCheck,

    // --- Editing & Formatting ---
    Edit,
    Pencil,
    PenTool,
    Eraser,
    Copy,
    Cut,
    Paste,
    Trash,
    Undo,
    Redo,
    RotateCw,
    RotateCcw,
    Refresh,
    Sync,
    Bold,
    Italic,
    Underline,
    Strikethrough,
    AlignLeft,
    AlignCenter,
    AlignRight,
    AlignJustify,
    List,
    ListOrdered,
    ListChecks,
    Indent,
    Outdent,
    Quote,
    Heading,
    Type,
    Hash,
    Link,
    Unlink,
    Crop,
    Scissors,
    Wand,
    Brush,
    Pipette,
    Highlighter,

    // --- Media & Controls ---
    Play,
    Pause,
    Stop,
    SkipBack,
    SkipForward,
    Rewind,
    FastForward,
    Volume,
    Volume1,
    Volume2,
    VolumeMute,
    Mic,
    MicOff,
    Headphones,
    Speaker,
    Music,
    Video,
    VideoOff,
    Camera,
    CameraOff,
    Image,
    Film,
    Cast,
    AirPlay,
    Repeat,
    Shuffle,
    Radio,
    Disc,

    // --- Communication & People ---
    Mail,
    MailOpen,
    Send,
    MessageCircle,
    MessageSquare,
    Phone,
    PhoneCall,
    PhoneOff,
    User,
    UserPlus,
    UserMinus,
    UserCheck,
    Users,
    Contact,
    AtSign,
    Share,
    Share2,
    ThumbsUp,
    ThumbsDown,
    Heart,
    HeartFilled,
    Star,
    StarFilled,
    Bookmark,
    BookmarkFilled,
    Flag,
    BellOff,
    BellRing,
    Megaphone,
    Rss,

    // --- Developer & Technical ---
    Code,
    Code2,
    Terminal,
    Command,
    Braces,
    Brackets,
    Bug,
    GitBranch,
    GitCommit,
    GitMerge,
    GitPullRequest,
    GitCompare,
    Database,
    Server,
    Cpu,
    MemoryStick,
    Chip,
    HardDriveDownload,
    Cloud,
    CloudUpload,
    CloudDownload,
    CloudOff,
    CloudCheck,
    Globe,
    Wifi,
    WifiOff,
    Bluetooth,
    Usb,
    Plug,
    Webhook,
    Key,
    Api,
    Binary,
    Regex,
    Package,
    Box,
    Boxes,
    Container,
    Workflow,

    // --- Security & Status ---
    Lock,
    Unlock,
    KeyRound,
    Fingerprint,
    ShieldCheck,
    ShieldAlert,
    ShieldOff,
    Eye,
    EyeOff,
    CheckCircle,
    XCircle,
    AlertCircle,
    HelpCircle,
    InfoCircle,
    PlusCircle,
    MinusCircle,
    Ban,
    Verified,
    Award,
    BadgeCheck,
    Flame,
    Zap,
    ZapOff,
    Activity,
    Pulse,

    // --- Time, Calendar & Weather ---
    Calendar,
    CalendarDays,
    CalendarPlus,
    CalendarCheck,
    Clock,
    Timer,
    Hourglass,
    Stopwatch,
    AlarmClock,
    History,
    Sunrise,
    Sunset,
    CloudRain,
    CloudSnow,
    Wind,
    Thermometer,
    Droplet,
    Umbrella,

    // --- Data, Charts & Layout ---
    BarChart,
    BarChart2,
    LineChart,
    PieChart,
    AreaChart,
    TrendingUp,
    TrendingDown,
    Gauge,
    Table,
    Grid,
    Columns,
    Rows,
    LayoutDashboard,
    LayoutList,
    LayoutGrid,
    SplitHorizontal,
    SplitVertical,
    Kanban,
    Filter,
    FilterX,
    SortAsc,
    SortDesc,
    SlidersHorizontal,
    ZoomIn,
    ZoomOut,
    Crosshair,
    Target,
    Move,
    GripVertical,
    GripHorizontal,
    Pin,
    PinOff,

    // --- Devices, Commerce & Misc ---
    Monitor,
    Laptop,
    Tablet,
    Smartphone,
    Watch,
    Tv,
    Keyboard,
    Mouse,
    Printer,
    Scanner,
    Battery,
    BatteryCharging,
    BatteryLow,
    Power,
    CreditCard,
    Wallet,
    ShoppingCart,
    ShoppingBag,
    Tag,
    Tags,
    Receipt,
    Percent,
    DollarSign,
    Briefcase,
    Building,
    Store,
    Truck,
    Lightbulb,
    Book,
    BookOpen,
    GraduationCap,
    Coffee,
    Wrench,
    Hammer,
    Cog,
    Rocket,
    Sparkle,
    Magnet,
    Puzzle,
    Anchor,
    Crown,
    Gift,
    Smile,
    Frown,
    Meh
}

/// <summary>
/// Builds crisp, resolution-independent <see cref="MacVectorPath"/> geometries for <see cref="MacIconGlyph"/>
/// scaled cleanly to fit any target <see cref="MacRect"/>.
/// Canonical 24x24 <see cref="MacVectorPath"/> instances are compiled once on demand and cached lock-free per glyph,
/// eliminating per-frame path allocations and enabling downstream <c>SkiaMacCanvas</c> native path cache hits.
/// </summary>
public static class MacGlyphPaths
{
    private const float ViewBox = 24f;
    private const float Kappa = 0.55228475f;
    private const int GlyphSlots = (int)MacIconGlyph.Meh + 1;
    private const int SolidBrushCacheSize = 16;

    private static readonly MacVectorPath?[] CanonicalPathCache = new MacVectorPath?[GlyphSlots];
    private static readonly MacSolidBrush?[] SolidBrushCache = new MacSolidBrush?[SolidBrushCacheSize];

    /// <summary>
    /// Returns <see langword="true"/> if <paramref name="glyph"/> represents a solid filled variant
    /// (such as <see cref="MacIconGlyph.HeartFilled"/>, <see cref="MacIconGlyph.StarFilled"/>,
    /// or <see cref="MacIconGlyph.BookmarkFilled"/>).
    /// </summary>
    public static bool IsFilledGlyph(MacIconGlyph glyph) =>
        glyph == MacIconGlyph.HeartFilled ||
        glyph == MacIconGlyph.StarFilled ||
        glyph == MacIconGlyph.BookmarkFilled;

    /// <summary>
    /// Creates a vector path for <paramref name="glyph"/> centered and scaled proportionally into <paramref name="bounds"/>.
    /// </summary>
    public static MacVectorPath CreatePath(MacIconGlyph glyph, MacRect bounds)
    {
        var path = new MacVectorPath();
        if (glyph == MacIconGlyph.None || bounds.IsEmpty)
            return path;

        MacVectorPath? canonical = GetCanonicalPath(glyph);
        if (canonical is null)
            return path;

        IReadOnlyList<MacPathCommand> commands = canonical.Commands;
        int count = commands.Count;
        if (count == 0)
            return path;

        float size = Math.Min(bounds.Width, bounds.Height);
        float scale = size / ViewBox;
        if (!(scale > 0f) || float.IsInfinity(scale))
            return path;

        float ox = bounds.X + (bounds.Width - size) * 0.5f;
        float oy = bounds.Y + (bounds.Height - size) * 0.5f;

        for (int i = 0; i < count; i++)
        {
            MacPathCommand cmd = commands[i];
            switch (cmd.Verb)
            {
                case MacPathVerb.MoveTo:
                    path.MoveTo(ox + cmd.X1 * scale, oy + cmd.Y1 * scale);
                    break;
                case MacPathVerb.LineTo:
                    path.LineTo(ox + cmd.X1 * scale, oy + cmd.Y1 * scale);
                    break;
                case MacPathVerb.QuadTo:
                    path.QuadTo(
                        ox + cmd.X1 * scale, oy + cmd.Y1 * scale,
                        ox + cmd.X2 * scale, oy + cmd.Y2 * scale);
                    break;
                case MacPathVerb.CubicTo:
                    path.CubicTo(
                        ox + cmd.X1 * scale, oy + cmd.Y1 * scale,
                        ox + cmd.X2 * scale, oy + cmd.Y2 * scale,
                        ox + cmd.X3 * scale, oy + cmd.Y3 * scale);
                    break;
                case MacPathVerb.Close:
                    path.Close();
                    break;
            }
        }

        return path;
    }

    /// <summary>
    /// Draws a crisp SF Symbols-style glyph directly onto <paramref name="canvas"/> using the cached
    /// canonical 24x24 <see cref="MacVectorPath"/> with uniform canvas transform scaling (zero per-frame
    /// path allocations). Filled glyph variants are rendered with a solid fill and optical stroke;
    /// standard glyphs are stroked cleanly at the requested logical <paramref name="strokeWidth"/>.
    /// </summary>
    public static void DrawGlyph(
        IMacCanvas canvas,
        MacIconGlyph glyph,
        MacRect bounds,
        MacColor color,
        float strokeWidth = 1.65f)
    {
        if (canvas is null || glyph == MacIconGlyph.None || bounds.IsEmpty)
            return;

        float size = Math.Min(bounds.Width, bounds.Height);
        if (!(size > 0f) || float.IsInfinity(size))
            return;

        float scale = size / ViewBox;
        if (!(scale > 1e-6f))
            return;

        MacVectorPath? canonical = GetCanonicalPath(glyph);
        if (canonical is null || canonical.Commands.Count == 0)
            return;

        float ox = bounds.X + (bounds.Width - size) * 0.5f;
        float oy = bounds.Y + (bounds.Height - size) * 0.5f;
        float canonicalStrokeWidth = strokeWidth > 0f && !float.IsInfinity(strokeWidth)
            ? strokeWidth / scale
            : 0f;

        canvas.Save();
        try
        {
            canvas.Translate(ox, oy);
            canvas.Scale(scale, scale);

            if (IsFilledGlyph(glyph))
            {
                canvas.DrawPath(
                    canonical,
                    fill: GetSolidBrush(color),
                    stroke: color,
                    strokeWidth: canonicalStrokeWidth * 0.5f,
                    roundCap: true);
            }
            else
            {
                canvas.DrawPath(
                    canonical,
                    fill: null,
                    stroke: color,
                    strokeWidth: canonicalStrokeWidth,
                    roundCap: true);
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private static MacSolidBrush GetSolidBrush(MacColor color)
    {
        uint argb = color.ToUInt32();
        int slot = (int)((argb ^ (argb >> 8) ^ (argb >> 16) ^ (argb >> 24)) & (SolidBrushCacheSize - 1));
        MacSolidBrush? cached = Volatile.Read(ref SolidBrushCache[slot]);
        if (cached is not null && cached.Color == color)
            return cached;

        var created = new MacSolidBrush(color);
        Volatile.Write(ref SolidBrushCache[slot], created);
        return created;
    }

    private static MacVectorPath? GetCanonicalPath(MacIconGlyph glyph)
    {
        int index = (int)glyph;
        if ((uint)index >= (uint)CanonicalPathCache.Length || index == 0)
            return null;

        MacVectorPath? cached = Volatile.Read(ref CanonicalPathCache[index]);
        if (cached is not null)
            return cached;

        MacVectorPath built = BuildCanonicalPath(glyph);
        MacVectorPath? existing = Interlocked.CompareExchange(ref CanonicalPathCache[index], built, null);
        return existing ?? built;
    }

    private static MacVectorPath BuildCanonicalPath(MacIconGlyph glyph)
    {
        if (glyph == MacIconGlyph.Sun)
            return BuildSunPath();

        if (glyph == MacIconGlyph.Settings)
            return BuildSettingsPath();

        string? data = GetPathData(glyph);
        if (string.IsNullOrEmpty(data))
            return new MacVectorPath();

        return ParseSvgPath(data!);
    }

    private static MacVectorPath BuildSunPath()
    {
        var path = new MacVectorPath();
        AddCircle(path, 12f, 12f, 4.2f);
        for (int i = 0; i < 8; i++)
        {
            double angle = i * (Math.PI / 4.0);
            float cos = (float)Math.Cos(angle);
            float sin = (float)Math.Sin(angle);
            path.MoveTo(12f + cos * 6.8f, 12f + sin * 6.8f);
            path.LineTo(12f + cos * 9.6f, 12f + sin * 9.6f);
        }

        return path;
    }

    private static MacVectorPath BuildSettingsPath()
    {
        var path = new MacVectorPath();
        AddCircle(path, 12f, 12f, 3.2f);

        const int teeth = 8;
        for (int i = 0; i < teeth; i++)
        {
            double a0 = (i * 2.0 * Math.PI / teeth) - 0.22;
            double a1 = (i * 2.0 * Math.PI / teeth) + 0.22;
            double a2 = ((i + 0.5) * 2.0 * Math.PI / teeth) - 0.16;
            double a3 = ((i + 0.5) * 2.0 * Math.PI / teeth) + 0.16;

            float p0x = 12f + (float)Math.Cos(a0) * 9.2f;
            float p0y = 12f + (float)Math.Sin(a0) * 9.2f;
            float p1x = 12f + (float)Math.Cos(a1) * 9.2f;
            float p1y = 12f + (float)Math.Sin(a1) * 9.2f;
            float p2x = 12f + (float)Math.Cos(a2) * 6.8f;
            float p2y = 12f + (float)Math.Sin(a2) * 6.8f;
            float p3x = 12f + (float)Math.Cos(a3) * 6.8f;
            float p3y = 12f + (float)Math.Sin(a3) * 6.8f;

            if (i == 0)
                path.MoveTo(p0x, p0y);
            else
                path.LineTo(p0x, p0y);

            path.LineTo(p1x, p1y);
            path.LineTo(p2x, p2y);
            path.LineTo(p3x, p3y);
        }

        path.Close();
        return path;
    }

    /// <summary>
    /// Parses a compact 24x24 SVG path string supporting M/m, L/l, H/h, V/v, C/c, S/s, Q/q, T/t, A/a, Z/z,
    /// plus circle (O cx cy r), ellipse (E cx cy rx ry), and rounded-rectangle (R x y w h r) primitives.
    /// </summary>
    private static MacVectorPath ParseSvgPath(string data)
    {
        var path = new MacVectorPath();
        int i = 0;
        int len = data.Length;

        float cx = 0f, cy = 0f;
        float sx = 0f, sy = 0f;
        float lastCtrlX = 0f, lastCtrlY = 0f;
        char activeCmd = '\0';
        char prevCmd = '\0';

        while (i < len)
        {
            SkipSeparators(data, ref i);
            if (i >= len)
                break;

            char ch = data[i];
            if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'))
            {
                activeCmd = ch;
                i++;
            }
            else if (activeCmd == '\0')
            {
                break;
            }

            switch (activeCmd)
            {
                case 'M':
                case 'm':
                {
                    if (!TryReadFloat(data, ref i, out float x) || !TryReadFloat(data, ref i, out float y))
                        return path;
                    if (activeCmd == 'm') { x += cx; y += cy; }
                    path.MoveTo(x, y);
                    cx = sx = x;
                    cy = sy = y;
                    prevCmd = activeCmd;
                    activeCmd = activeCmd == 'M' ? 'L' : 'l';
                    break;
                }

                case 'L':
                case 'l':
                {
                    if (!TryReadFloat(data, ref i, out float x) || !TryReadFloat(data, ref i, out float y))
                        return path;
                    if (activeCmd == 'l') { x += cx; y += cy; }
                    path.LineTo(x, y);
                    cx = x;
                    cy = y;
                    prevCmd = activeCmd;
                    break;
                }

                case 'H':
                case 'h':
                {
                    if (!TryReadFloat(data, ref i, out float x))
                        return path;
                    if (activeCmd == 'h') x += cx;
                    path.LineTo(x, cy);
                    cx = x;
                    prevCmd = activeCmd;
                    break;
                }

                case 'V':
                case 'v':
                {
                    if (!TryReadFloat(data, ref i, out float y))
                        return path;
                    if (activeCmd == 'v') y += cy;
                    path.LineTo(cx, y);
                    cy = y;
                    prevCmd = activeCmd;
                    break;
                }

                case 'C':
                case 'c':
                {
                    if (!TryReadFloat(data, ref i, out float x1) || !TryReadFloat(data, ref i, out float y1) ||
                        !TryReadFloat(data, ref i, out float x2) || !TryReadFloat(data, ref i, out float y2) ||
                        !TryReadFloat(data, ref i, out float x) || !TryReadFloat(data, ref i, out float y))
                        return path;
                    if (activeCmd == 'c')
                    {
                        x1 += cx; y1 += cy;
                        x2 += cx; y2 += cy;
                        x += cx; y += cy;
                    }
                    path.CubicTo(x1, y1, x2, y2, x, y);
                    lastCtrlX = x2;
                    lastCtrlY = y2;
                    cx = x;
                    cy = y;
                    prevCmd = activeCmd;
                    break;
                }

                case 'S':
                case 's':
                {
                    if (!TryReadFloat(data, ref i, out float x2) || !TryReadFloat(data, ref i, out float y2) ||
                        !TryReadFloat(data, ref i, out float x) || !TryReadFloat(data, ref i, out float y))
                        return path;
                    float x1 = (prevCmd == 'C' || prevCmd == 'c' || prevCmd == 'S' || prevCmd == 's')
                        ? (2f * cx - lastCtrlX)
                        : cx;
                    float y1 = (prevCmd == 'C' || prevCmd == 'c' || prevCmd == 'S' || prevCmd == 's')
                        ? (2f * cy - lastCtrlY)
                        : cy;
                    if (activeCmd == 's')
                    {
                        x2 += cx; y2 += cy;
                        x += cx; y += cy;
                    }
                    path.CubicTo(x1, y1, x2, y2, x, y);
                    lastCtrlX = x2;
                    lastCtrlY = y2;
                    cx = x;
                    cy = y;
                    prevCmd = activeCmd;
                    break;
                }

                case 'Q':
                case 'q':
                {
                    if (!TryReadFloat(data, ref i, out float x1) || !TryReadFloat(data, ref i, out float y1) ||
                        !TryReadFloat(data, ref i, out float x) || !TryReadFloat(data, ref i, out float y))
                        return path;
                    if (activeCmd == 'q')
                    {
                        x1 += cx; y1 += cy;
                        x += cx; y += cy;
                    }
                    path.QuadTo(x1, y1, x, y);
                    lastCtrlX = x1;
                    lastCtrlY = y1;
                    cx = x;
                    cy = y;
                    prevCmd = activeCmd;
                    break;
                }

                case 'T':
                case 't':
                {
                    if (!TryReadFloat(data, ref i, out float x) || !TryReadFloat(data, ref i, out float y))
                        return path;
                    float x1 = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't')
                        ? (2f * cx - lastCtrlX)
                        : cx;
                    float y1 = (prevCmd == 'Q' || prevCmd == 'q' || prevCmd == 'T' || prevCmd == 't')
                        ? (2f * cy - lastCtrlY)
                        : cy;
                    if (activeCmd == 't')
                    {
                        x += cx; y += cy;
                    }
                    path.QuadTo(x1, y1, x, y);
                    lastCtrlX = x1;
                    lastCtrlY = y1;
                    cx = x;
                    cy = y;
                    prevCmd = activeCmd;
                    break;
                }

                case 'A':
                case 'a':
                {
                    if (!TryReadFloat(data, ref i, out float rx) || !TryReadFloat(data, ref i, out float ry) ||
                        !TryReadFloat(data, ref i, out float xAxisRot) ||
                        !TryReadFlag(data, ref i, out bool largeArc) ||
                        !TryReadFlag(data, ref i, out bool sweep) ||
                        !TryReadFloat(data, ref i, out float x) || !TryReadFloat(data, ref i, out float y))
                        return path;
                    if (activeCmd == 'a') { x += cx; y += cy; }
                    AddEllipticalArc(path, cx, cy, rx, ry, xAxisRot, largeArc, sweep, x, y);
                    cx = x;
                    cy = y;
                    prevCmd = activeCmd;
                    break;
                }

                case 'Z':
                case 'z':
                {
                    path.Close();
                    cx = sx;
                    cy = sy;
                    prevCmd = activeCmd;
                    activeCmd = '\0';
                    break;
                }

                case 'O':
                {
                    if (!TryReadFloat(data, ref i, out float ocx) ||
                        !TryReadFloat(data, ref i, out float ocy) ||
                        !TryReadFloat(data, ref i, out float r))
                        return path;
                    AddCircle(path, ocx, ocy, r);
                    cx = sx = ocx + r;
                    cy = sy = ocy;
                    prevCmd = activeCmd;
                    break;
                }

                case 'E':
                {
                    if (!TryReadFloat(data, ref i, out float ecx) ||
                        !TryReadFloat(data, ref i, out float ecy) ||
                        !TryReadFloat(data, ref i, out float erx) ||
                        !TryReadFloat(data, ref i, out float ery))
                        return path;
                    AddEllipse(path, ecx, ecy, erx, ery);
                    cx = sx = ecx + erx;
                    cy = sy = ecy;
                    prevCmd = activeCmd;
                    break;
                }

                case 'R':
                {
                    if (!TryReadFloat(data, ref i, out float rx) ||
                        !TryReadFloat(data, ref i, out float ry) ||
                        !TryReadFloat(data, ref i, out float rw) ||
                        !TryReadFloat(data, ref i, out float rh) ||
                        !TryReadFloat(data, ref i, out float rr))
                        return path;
                    AddRoundedRect(path, rx, ry, rw, rh, rr);
                    float cr = Math.Min(rr, Math.Min(rw, rh) * 0.5f);
                    cx = sx = rx + cr;
                    cy = sy = ry;
                    prevCmd = activeCmd;
                    break;
                }

                default:
                    return path;
            }
        }

        return path;
    }

    private static void SkipSeparators(string s, ref int i)
    {
        int len = s.Length;
        while (i < len)
        {
            char c = s[i];
            if (c == ' ' || c == ',' || c == '\t' || c == '\r' || c == '\n')
                i++;
            else
                break;
        }
    }

    private static bool TryReadFlag(string s, ref int i, out bool flag)
    {
        SkipSeparators(s, ref i);
        if (i < s.Length)
        {
            char c = s[i];
            if (c == '0')
            {
                i++;
                flag = false;
                return true;
            }
            if (c == '1')
            {
                i++;
                flag = true;
                return true;
            }
        }

        flag = false;
        return false;
    }

    private static bool TryReadFloat(string s, ref int i, out float value)
    {
        SkipSeparators(s, ref i);
        int len = s.Length;
        if (i >= len)
        {
            value = 0f;
            return false;
        }

        int start = i;
        double sign = 1.0;
        if (s[i] == '-')
        {
            sign = -1.0;
            i++;
        }
        else if (s[i] == '+')
        {
            i++;
        }

        bool hasDigit = false;
        double result = 0.0;
        while (i < len && s[i] >= '0' && s[i] <= '9')
        {
            hasDigit = true;
            result = result * 10.0 + (s[i] - '0');
            i++;
        }

        if (i < len && s[i] == '.')
        {
            i++;
            double frac = 0.1;
            while (i < len && s[i] >= '0' && s[i] <= '9')
            {
                hasDigit = true;
                result += (s[i] - '0') * frac;
                frac *= 0.1;
                i++;
            }
        }

        if (!hasDigit)
        {
            i = start;
            value = 0f;
            return false;
        }

        if (i < len && (s[i] == 'e' || s[i] == 'E'))
        {
            int expPos = i;
            i++;
            int expSign = 1;
            if (i < len && s[i] == '-')
            {
                expSign = -1;
                i++;
            }
            else if (i < len && s[i] == '+')
            {
                i++;
            }

            bool hasExp = false;
            int exp = 0;
            while (i < len && s[i] >= '0' && s[i] <= '9')
            {
                hasExp = true;
                exp = exp * 10 + (s[i] - '0');
                i++;
            }

            if (hasExp)
                result *= Math.Pow(10.0, expSign * exp);
            else
                i = expPos;
        }

        value = (float)(sign * result);
        return true;
    }

    private static void AddCircle(MacVectorPath path, float cx, float cy, float r)
    {
        AddEllipse(path, cx, cy, r, r);
    }

    private static void AddEllipse(MacVectorPath path, float cx, float cy, float rx, float ry)
    {
        float kx = rx * Kappa;
        float ky = ry * Kappa;
        path.MoveTo(cx + rx, cy);
        path.CubicTo(cx + rx, cy + ky, cx + kx, cy + ry, cx, cy + ry);
        path.CubicTo(cx - kx, cy + ry, cx - rx, cy + ky, cx - rx, cy);
        path.CubicTo(cx - rx, cy - ky, cx - kx, cy - ry, cx, cy - ry);
        path.CubicTo(cx + kx, cy - ry, cx + rx, cy - ky, cx + rx, cy);
        path.Close();
    }

    private static void AddRoundedRect(MacVectorPath path, float x, float y, float w, float h, float r)
    {
        float cr = Math.Min(r, Math.Min(w, h) * 0.5f);
        if (cr <= 0.001f)
        {
            path.MoveTo(x, y);
            path.LineTo(x + w, y);
            path.LineTo(x + w, y + h);
            path.LineTo(x, y + h);
            path.Close();
            return;
        }

        float k = cr * Kappa;
        path.MoveTo(x + cr, y);
        path.LineTo(x + w - cr, y);
        path.CubicTo(x + w - cr + k, y, x + w, y + cr - k, x + w, y + cr);
        path.LineTo(x + w, y + h - cr);
        path.CubicTo(x + w, y + h - cr + k, x + w - cr + k, y + h, x + w - cr, y + h);
        path.LineTo(x + cr, y + h);
        path.CubicTo(x + cr - k, y + h, x, y + h - cr + k, x, y + h - cr);
        path.LineTo(x, y + cr);
        path.CubicTo(x, y + cr - k, x + cr - k, y, x + cr, y);
        path.Close();
    }

    private static void AddEllipticalArc(
        MacVectorPath path,
        float x1,
        float y1,
        float rxIn,
        float ryIn,
        float xAxisRotationDeg,
        bool largeArc,
        bool sweep,
        float x2,
        float y2)
    {
        if (Math.Abs(x1 - x2) < 1e-6f && Math.Abs(y1 - y2) < 1e-6f)
            return;

        double rx = Math.Abs(rxIn);
        double ry = Math.Abs(ryIn);
        if (rx < 1e-6 || ry < 1e-6)
        {
            path.LineTo(x2, y2);
            return;
        }

        double phi = xAxisRotationDeg * (Math.PI / 180.0);
        double cosPhi = Math.Cos(phi);
        double sinPhi = Math.Sin(phi);

        double dx2 = (x1 - x2) * 0.5;
        double dy2 = (y1 - y2) * 0.5;
        double x1p = cosPhi * dx2 + sinPhi * dy2;
        double y1p = -sinPhi * dx2 + cosPhi * dy2;

        double rxSq = rx * rx;
        double rySq = ry * ry;
        double x1pSq = x1p * x1p;
        double y1pSq = y1p * y1p;

        double lambda = x1pSq / rxSq + y1pSq / rySq;
        if (lambda > 1.0)
        {
            double s = Math.Sqrt(lambda);
            rx *= s;
            ry *= s;
            rxSq = rx * rx;
            rySq = ry * ry;
        }

        double sign = (largeArc == sweep) ? -1.0 : 1.0;
        double num = Math.Max(0.0, rxSq * rySq - rxSq * y1pSq - rySq * x1pSq);
        double den = rxSq * y1pSq + rySq * x1pSq;
        double coef = den < 1e-12 ? 0.0 : sign * Math.Sqrt(num / den);

        double cxp = coef * (rx * y1p / ry);
        double cyp = coef * -(ry * x1p / rx);

        double cx = cosPhi * cxp - sinPhi * cyp + (x1 + x2) * 0.5;
        double cy = sinPhi * cxp + cosPhi * cyp + (y1 + y2) * 0.5;

        double ux = (x1p - cxp) / rx;
        double uy = (y1p - cyp) / ry;
        double vx = (-x1p - cxp) / rx;
        double vy = (-y1p - cyp) / ry;

        double theta1 = VectorAngle(1.0, 0.0, ux, uy);
        double dTheta = VectorAngle(ux, uy, vx, vy);
        if (!sweep && dTheta > 0.0)
            dTheta -= 2.0 * Math.PI;
        else if (sweep && dTheta < 0.0)
            dTheta += 2.0 * Math.PI;

        int segments = Math.Max(1, (int)Math.Ceiling(Math.Abs(dTheta) / (Math.PI * 0.5)));
        double delta = dTheta / segments;
        double alpha = (4.0 / 3.0) * Math.Tan(delta * 0.25);

        for (int seg = 0; seg < segments; seg++)
        {
            double t1 = theta1 + seg * delta;
            double t2 = t1 + delta;
            double cos1 = Math.Cos(t1);
            double sin1 = Math.Sin(t1);
            double cos2 = Math.Cos(t2);
            double sin2 = Math.Sin(t2);

            double c1x = cos1 - alpha * sin1;
            double c1y = sin1 + alpha * cos1;
            double c2x = cos2 + alpha * sin2;
            double c2y = sin2 - alpha * cos2;

            float cp1x = (float)(cx + cosPhi * (rx * c1x) - sinPhi * (ry * c1y));
            float cp1y = (float)(cy + sinPhi * (rx * c1x) + cosPhi * (ry * c1y));
            float cp2x = (float)(cx + cosPhi * (rx * c2x) - sinPhi * (ry * c2y));
            float cp2y = (float)(cy + sinPhi * (rx * c2x) + cosPhi * (ry * c2y));

            float endX = seg == segments - 1
                ? x2
                : (float)(cx + cosPhi * (rx * cos2) - sinPhi * (ry * sin2));
            float endY = seg == segments - 1
                ? y2
                : (float)(cy + sinPhi * (rx * cos2) + cosPhi * (ry * sin2));

            path.CubicTo(cp1x, cp1y, cp2x, cp2y, endX, endY);
        }
    }

    private static double VectorAngle(double ux, double uy, double vx, double vy)
    {
        double dot = ux * vx + uy * vy;
        double len = Math.Sqrt((ux * ux + uy * uy) * (vx * vx + vy * vy));
        double cosVal = len < 1e-12 ? 1.0 : dot / len;
        if (cosVal < -1.0) cosVal = -1.0;
        else if (cosVal > 1.0) cosVal = 1.0;
        double angle = Math.Acos(cosVal);
        if (ux * vy - uy * vx < 0.0)
            angle = -angle;
        return angle;
    }

    private static string? GetPathData(MacIconGlyph glyph) => glyph switch
    {
        // --- Core / Original (1..19; Sun & Settings use procedural builders) ---
        MacIconGlyph.Overview =>
            "R 3.2 3.2 7.6 7.6 2 R 13.2 3.2 7.6 7.6 2 R 3.2 13.2 7.6 7.6 2 R 13.2 13.2 7.6 7.6 2",
        MacIconGlyph.Sparkles =>
            "M 10.5 2.5 Q 11.3 9.7 18.5 10.5 Q 11.3 11.3 10.5 18.5 Q 9.7 11.3 2.5 10.5 Q 9.7 9.7 10.5 2.5 Z M 18.5 14.5 Q 18.9 17.6 21.8 18 Q 18.9 18.4 18.5 21.5 Q 18.1 18.4 15.2 18 Q 18.1 17.6 18.5 14.5 Z",
        MacIconGlyph.Sliders =>
            "M 3 6 H 7 M 11 6 H 21 O 9 6 2 M 3 12 H 13.5 M 17.5 12 H 21 O 15.5 12 2 M 3 18 H 8.5 M 12.5 18 H 21 O 10.5 18 2",
        MacIconGlyph.Layers =>
            "M 12 3.2 L 21 8.2 L 12 13.2 L 3 8.2 Z M 3 12.2 L 12 17.2 L 21 12.2 M 3 16.2 L 12 21.2 L 21 16.2",
        MacIconGlyph.Bell =>
            "M 18 9.5 C 18 6 15.3 3.5 12 3.5 C 8.7 3.5 6 6 6 9.5 C 6 14.5 4 16.5 3.5 17.5 L 20.5 17.5 C 20 16.5 18 14.5 18 9.5 Z M 9.8 19.6 Q 12 21.8 14.2 19.6",
        MacIconGlyph.Search =>
            "O 10.5 10.5 6.5 M 15.3 15.3 L 20.5 20.5",
        MacIconGlyph.Moon =>
            "M 19.8 14.8 C 18.6 18.2 15.4 20.5 11.7 20.5 C 7 20.5 3.3 16.8 3.3 12.1 C 3.3 8.2 5.9 4.9 9.5 3.9 C 8.6 7.8 10.8 12.1 14.7 13.8 C 16.4 14.6 18.2 14.9 19.8 14.8 Z",
        MacIconGlyph.Folder =>
            "M 3 7.2 C 3 5.8 4.1 4.8 5.5 4.8 L 9.2 4.8 L 11.3 7.2 L 18.5 7.2 C 19.9 7.2 21 8.3 21 9.7 L 21 17.5 C 21 18.9 19.9 20 18.5 20 L 5.5 20 C 4.1 20 3 18.9 3 17.5 Z",
        MacIconGlyph.Check =>
            "M 4.8 12.6 L 9.6 17.4 L 19.4 6.8",
        MacIconGlyph.Close =>
            "M 6 6 L 18 18 M 18 6 L 6 18",
        MacIconGlyph.Plus =>
            "M 12 5 L 12 19 M 5 12 L 19 12",
        MacIconGlyph.Minus =>
            "M 5 12 L 19 12",
        MacIconGlyph.ChevronRight =>
            "M 9 5.5 L 15.5 12 L 9 18.5",
        MacIconGlyph.Info =>
            "O 12 12 9 M 12 10.8 L 12 16.6 O 12 7.6 0.7",
        MacIconGlyph.Warning =>
            "M 10.6 4.4 C 11.3 3.2 12.7 3.2 13.4 4.4 L 20.8 17.6 C 21.4 18.8 20.6 20.2 19.3 20.2 L 4.7 20.2 C 3.4 20.2 2.6 18.8 3.2 17.6 Z M 12 9.2 L 12 14.2 O 12 17 0.7",
        MacIconGlyph.Shield =>
            "M 12 2.8 L 19.5 5.8 L 19.5 11.8 C 19.5 16.6 16.2 19.8 12 21.4 C 7.8 19.8 4.5 16.6 4.5 11.8 L 4.5 5.8 Z",
        MacIconGlyph.Palette =>
            "M 12 3 C 6.9 3 3 6.9 3 12 C 3 17.1 6.9 21 12 21 C 13.8 21 14.8 19.7 14.4 18.2 C 14.1 17.1 14.9 16 16.1 16 L 18.1 16 C 19.9 16 21 14.4 21 12.2 C 21 6.8 17.1 3 12 3 Z O 7.8 10.2 1.1 O 10.8 7.2 1.1 O 15.2 7.8 1.1 O 17.2 11.4 1.1",

        // --- Navigation & Arrows ---
        MacIconGlyph.ChevronLeft =>
            "M 15 5.5 L 8.5 12 L 15 18.5",
        MacIconGlyph.ChevronUp =>
            "M 5.5 15 L 12 8.5 L 18.5 15",
        MacIconGlyph.ChevronDown =>
            "M 5.5 9 L 12 15.5 L 18.5 9",
        MacIconGlyph.ChevronsLeft =>
            "M 11.5 6.5 L 6 12 L 11.5 17.5 M 17.5 6.5 L 12 12 L 17.5 17.5",
        MacIconGlyph.ChevronsRight =>
            "M 6.5 6.5 L 12 12 L 6.5 17.5 M 12.5 6.5 L 18 12 L 12.5 17.5",
        MacIconGlyph.ChevronsUpDown =>
            "M 7.5 9 L 12 4.5 L 16.5 9 M 7.5 15 L 12 19.5 L 16.5 15",
        MacIconGlyph.ArrowLeft =>
            "M 19 12 H 5 M 11.5 5.5 L 5 12 L 11.5 18.5",
        MacIconGlyph.ArrowRight =>
            "M 5 12 H 19 M 12.5 5.5 L 19 12 L 12.5 18.5",
        MacIconGlyph.ArrowUp =>
            "M 12 19 V 5 M 5.5 11.5 L 12 5 L 18.5 11.5",
        MacIconGlyph.ArrowDown =>
            "M 12 5 V 19 M 5.5 12.5 L 12 19 L 18.5 12.5",
        MacIconGlyph.ArrowUpRight =>
            "M 7 17 L 17 7 M 9 7 H 17 V 15",
        MacIconGlyph.ArrowDownLeft =>
            "M 17 7 L 7 17 M 15 17 H 7 V 9",
        MacIconGlyph.ArrowUpDown =>
            "M 8 19 V 5 M 5 8 L 8 5 L 11 8 M 16 5 V 19 M 13 16 L 16 19 L 19 16",
        MacIconGlyph.ArrowLeftRight =>
            "M 19 8 H 5 M 8 5 L 5 8 L 8 11 M 5 16 H 19 M 16 13 L 19 16 L 16 19",
        MacIconGlyph.CornerDownLeft =>
            "M 9 10 L 4.5 14.5 L 9 19 M 19.5 5 V 11 A 3.5 3.5 0 0 1 16 14.5 H 4.5",
        MacIconGlyph.CornerUpRight =>
            "M 15 14 L 19.5 9.5 L 15 5 M 4.5 19 V 13 A 3.5 3.5 0 0 1 8 9.5 H 19.5",
        MacIconGlyph.Home =>
            "M 3.5 10.5 L 12 3.5 L 20.5 10.5 M 5.5 9 V 19 A 1.5 1.5 0 0 0 7 20.5 H 17 A 1.5 1.5 0 0 0 18.5 19 V 9 M 9.5 20.5 V 14.5 A 1 1 0 0 1 10.5 13.5 H 13.5 A 1 1 0 0 1 14.5 14.5 V 20.5",
        MacIconGlyph.Compass =>
            "O 12 12 9 M 15.8 8.2 L 13.8 13.8 L 8.2 15.8 L 10.2 10.2 Z",
        MacIconGlyph.Map =>
            "M 3.5 6.5 L 9 4 L 15 6.5 L 20.5 4 V 17.5 L 15 20 L 9 17.5 L 3.5 20 Z M 9 4 V 17.5 M 15 6.5 V 20",
        MacIconGlyph.MapPin =>
            "M 19.5 10.2 C 19.5 15.5 12 21 12 21 C 12 21 4.5 15.5 4.5 10.2 A 7.5 7.5 0 1 1 19.5 10.2 Z O 12 10.2 2.6",
        MacIconGlyph.Navigation =>
            "M 3.5 11.2 L 20.2 3.8 L 12.8 20.5 L 11 13 Z",
        MacIconGlyph.Menu =>
            "M 4 6.5 H 20 M 4 12 H 20 M 4 17.5 H 20",
        MacIconGlyph.MoreHorizontal =>
            "O 5.5 12 1.2 O 12 12 1.2 O 18.5 12 1.2",
        MacIconGlyph.MoreVertical =>
            "O 12 5.5 1.2 O 12 12 1.2 O 12 18.5 1.2",
        MacIconGlyph.ExternalLink =>
            "M 14.5 4 H 20 V 9.5 M 10.5 13.5 L 20 4 M 18 13.5 V 18 A 2 2 0 0 1 16 20 H 6 A 2 2 0 0 1 4 18 V 8 A 2 2 0 0 1 6 6 H 10.5",
        MacIconGlyph.LogIn =>
            "M 15 4 H 18 A 2 2 0 0 1 20 6 V 18 A 2 2 0 0 1 18 20 H 15 M 10.5 16.5 L 15 12 L 10.5 7.5 M 15 12 H 4",
        MacIconGlyph.LogOut =>
            "M 9 20 H 6 A 2 2 0 0 1 4 18 V 6 A 2 2 0 0 1 6 4 H 9 M 15.5 16.5 L 20 12 L 15.5 7.5 M 20 12 H 9.5",
        MacIconGlyph.SidebarLeft =>
            "R 3 4 18 16 2.5 M 9 4 V 20 M 5.5 8.5 H 6.8 M 5.5 12 H 6.8",
        MacIconGlyph.SidebarRight =>
            "R 3 4 18 16 2.5 M 15 4 V 20 M 17.2 8.5 H 18.5 M 17.2 12 H 18.5",
        MacIconGlyph.PanelTop =>
            "R 3 4 18 16 2.5 M 3 9.5 H 21",
        MacIconGlyph.PanelBottom =>
            "R 3 4 18 16 2.5 M 3 14.5 H 21",
        MacIconGlyph.Maximize =>
            "M 8.5 4 H 5.5 A 1.5 1.5 0 0 0 4 5.5 V 8.5 M 15.5 4 H 18.5 A 1.5 1.5 0 0 1 20 5.5 V 8.5 M 20 15.5 V 18.5 A 1.5 1.5 0 0 1 18.5 20 H 15.5 M 8.5 20 H 5.5 A 1.5 1.5 0 0 1 4 18.5 V 15.5",
        MacIconGlyph.Minimize =>
            "M 4 8.5 H 7 A 1.5 1.5 0 0 0 8.5 7 V 4 M 20 8.5 H 17 A 1.5 1.5 0 0 1 15.5 7 V 4 M 15.5 20 V 17 A 1.5 1.5 0 0 1 17 15.5 H 20 M 8.5 20 V 17 A 1.5 1.5 0 0 0 7 15.5 H 4",
        MacIconGlyph.Expand =>
            "M 14.5 4 H 20 V 9.5 M 20 4 L 14 10 M 9.5 20 H 4 V 14.5 M 4 20 L 10 14",
        MacIconGlyph.Shrink =>
            "M 14 4.5 V 10 H 19.5 M 20 4 L 14 10 M 10 19.5 V 14 H 4.5 M 4 20 L 10 14",

        // --- Files & Folders ---
        MacIconGlyph.File =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19",
        MacIconGlyph.FileText =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 M 8.5 8.5 H 11 M 8.5 12.5 H 15.5 M 8.5 16 H 15.5",
        MacIconGlyph.FileCode =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 M 10 12.2 L 8 14.2 L 10 16.2 M 14 12.2 L 16 14.2 L 14 16.2",
        MacIconGlyph.FileImage =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 O 9.5 11.8 1.1 M 5.8 18.8 L 10.5 14 L 13.8 17.2 L 15.8 15.2 L 18.5 18",
        MacIconGlyph.FileVideo =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 M 10 11.5 L 15.2 14.5 L 10 17.5 Z",
        MacIconGlyph.FileAudio =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 M 11 16.8 V 11.5 L 15.5 10.5 V 15.6 O 9.8 16.8 1.2 O 14.3 15.6 1.2",
        MacIconGlyph.FileArchive =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 M 10 8.5 H 11.6 M 12.4 11 H 14 M 10 13.5 H 11.6 R 10.4 15.8 3.2 2.6 0.8",
        MacIconGlyph.FilePdf =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 M 8.2 17 V 11.5 H 10.4 A 1.5 1.5 0 0 1 10.4 14.5 H 8.2 M 13.6 17 V 11.5 H 15 A 2 2 0 0 1 15 17 Z",
        MacIconGlyph.FileSpreadsheet =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 R 8 11.5 8 6.5 1 M 8 14.8 H 16 M 12 11.5 V 18",
        MacIconGlyph.FilePlus =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 M 12 11.5 V 17.5 M 9 14.5 H 15",
        MacIconGlyph.FileCheck =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 M 9 14.8 L 11.2 17 L 15.5 12.5",
        MacIconGlyph.FileX =>
            "M 7 3 H 14 L 19 8 V 19 A 2 2 0 0 1 17 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 Z M 14 3 V 8 H 19 M 9.5 12 L 14.5 17 M 14.5 12 L 9.5 17",
        MacIconGlyph.FileSearch =>
            "M 11.5 21 H 7 A 2 2 0 0 1 5 19 V 5 A 2 2 0 0 1 7 3 H 14 L 19 8 V 10.5 M 14 3 V 8 H 19 O 15.5 15.5 3 M 17.8 17.8 L 20.5 20.5",
        MacIconGlyph.FolderOpen =>
            "M 3 18.2 V 6.5 A 2 2 0 0 1 5 4.5 H 9 L 11 7 H 18 A 2 2 0 0 1 20 9 V 10.5 M 3 18.2 L 5.2 11.8 A 1.5 1.5 0 0 1 6.6 10.7 H 20 A 1.2 1.2 0 0 1 21.1 12.2 L 19.1 18.5 A 1.5 1.5 0 0 1 17.7 19.6 H 4.5 A 1.5 1.5 0 0 1 3 18.2 Z",
        MacIconGlyph.FolderPlus =>
            "M 3 7.2 C 3 5.8 4.1 4.8 5.5 4.8 H 9.2 L 11.3 7.2 H 18.5 C 19.9 7.2 21 8.3 21 9.7 V 17.5 C 21 18.9 19.9 20 18.5 20 H 5.5 C 4.1 20 3 18.9 3 17.5 Z M 12 10.8 V 16.4 M 9.2 13.6 H 14.8",
        MacIconGlyph.FolderMinus =>
            "M 3 7.2 C 3 5.8 4.1 4.8 5.5 4.8 H 9.2 L 11.3 7.2 H 18.5 C 19.9 7.2 21 8.3 21 9.7 V 17.5 C 21 18.9 19.9 20 18.5 20 H 5.5 C 4.1 20 3 18.9 3 17.5 Z M 9.2 13.6 H 14.8",
        MacIconGlyph.FolderCheck =>
            "M 3 7.2 C 3 5.8 4.1 4.8 5.5 4.8 H 9.2 L 11.3 7.2 H 18.5 C 19.9 7.2 21 8.3 21 9.7 V 17.5 C 21 18.9 19.9 20 18.5 20 H 5.5 C 4.1 20 3 18.9 3 17.5 Z M 9 13.8 L 11.2 16 L 15.5 11.5",
        MacIconGlyph.FolderSearch =>
            "M 11.5 20 H 5.5 C 4.1 20 3 18.9 3 17.5 V 7.2 C 3 5.8 4.1 4.8 5.5 4.8 H 9.2 L 11.3 7.2 H 18.5 C 19.9 7.2 21 8.3 21 9.7 V 11 O 16 15.8 2.8 M 18.2 18 L 20.8 20.6",
        MacIconGlyph.FolderTree =>
            "M 4.5 4 V 16 A 1.5 1.5 0 0 0 6 17.5 H 9.5 M 4.5 8 H 9.5 M 10 5.5 A 1 1 0 0 1 11 4.5 H 13.8 L 15 6 H 19.5 A 1 1 0 0 1 20.5 7 V 10 A 1 1 0 0 1 19.5 11 H 11 A 1 1 0 0 1 10 10 Z M 10 14.5 A 1 1 0 0 1 11 13.5 H 13.8 L 15 15 H 19.5 A 1 1 0 0 1 20.5 16 V 19 A 1 1 0 0 1 19.5 20 H 11 A 1 1 0 0 1 10 19 Z",
        MacIconGlyph.Archive =>
            "R 3 4 18 4.5 1.2 M 4.5 8.5 V 18 A 2 2 0 0 0 6.5 20 H 17.5 A 2 2 0 0 0 19.5 18 V 8.5 M 9.5 12.5 H 14.5",
        MacIconGlyph.Inbox =>
            "M 4 13 H 8.5 L 10 15.5 H 14 L 15.5 13 H 20 M 5.8 5.2 L 3.8 12.5 V 18 A 2 2 0 0 0 5.8 20 H 18.2 A 2 2 0 0 0 20.2 18 V 12.5 L 18.2 5.2 A 2 2 0 0 0 16.3 4 H 7.7 A 2 2 0 0 0 5.8 5.2 Z",
        MacIconGlyph.HardDrive =>
            "M 3.5 13.5 H 20.5 M 5.7 5.2 L 3.5 13.5 V 17.5 A 2 2 0 0 0 5.5 19.5 H 18.5 A 2 2 0 0 0 20.5 17.5 V 13.5 L 18.3 5.2 A 2 2 0 0 0 16.4 4 H 7.6 A 2 2 0 0 0 5.7 5.2 Z O 7 16.5 0.7 O 10.2 16.5 0.7",
        MacIconGlyph.Save =>
            "M 5.5 4 H 16 L 20 8 V 19 A 1.5 1.5 0 0 1 18.5 20.5 H 5.5 A 1.5 1.5 0 0 1 4 19 V 5.5 A 1.5 1.5 0 0 1 5.5 4 Z M 7.5 20.5 V 13.5 H 16.5 V 20.5 M 7.5 4 V 8.5 H 14.5 V 4",
        MacIconGlyph.SaveAll =>
            "M 8.5 6.5 H 16.5 L 20 10 V 19 A 1.5 1.5 0 0 1 18.5 20.5 H 8.5 A 1.5 1.5 0 0 1 7 19 V 8 A 1.5 1.5 0 0 1 8.5 6.5 Z M 10 20.5 V 15 H 17 V 20.5 M 10 6.5 V 10 H 15 M 4 16.5 V 5.5 A 1.5 1.5 0 0 1 5.5 4 H 15",
        MacIconGlyph.Download =>
            "M 12 4 V 15 M 7.5 10.5 L 12 15 L 16.5 10.5 M 4 15.5 V 18 A 2 2 0 0 0 6 20 H 18 A 2 2 0 0 0 20 18 V 15.5",
        MacIconGlyph.Upload =>
            "M 12 15 V 4 M 7.5 8.5 L 12 4 L 16.5 8.5 M 4 15.5 V 18 A 2 2 0 0 0 6 20 H 18 A 2 2 0 0 0 20 18 V 15.5",
        MacIconGlyph.Import =>
            "M 14 21 H 6.5 A 2 2 0 0 1 4.5 19 V 5 A 2 2 0 0 1 6.5 3 H 13.5 L 18 7.5 V 10 M 13.5 3 V 7.5 H 18 M 20.5 15 H 12.5 M 15.5 12 L 12.5 15 L 15.5 18",
        MacIconGlyph.Export =>
            "M 14 21 H 6.5 A 2 2 0 0 1 4.5 19 V 5 A 2 2 0 0 1 6.5 3 H 13.5 L 18 7.5 V 10 M 13.5 3 V 7.5 H 18 M 12.5 15 H 20.5 M 17.5 12 L 20.5 15 L 17.5 18",
        MacIconGlyph.Paperclip =>
            "M 20.5 11.2 L 11.4 20.3 A 4.5 4.5 0 0 1 5 13.9 L 14.1 4.8 A 3 3 0 0 1 18.3 9 L 9.4 17.9 A 1.5 1.5 0 0 1 7.3 15.8 L 15.5 7.6",
        MacIconGlyph.Clipboard =>
            "R 8.5 3 7 3.5 1.2 M 15.5 4.8 H 17.5 A 2 2 0 0 1 19.5 6.8 V 19 A 2 2 0 0 1 17.5 21 H 6.5 A 2 2 0 0 1 4.5 19 V 6.8 A 2 2 0 0 1 6.5 4.8 H 8.5",
        MacIconGlyph.ClipboardCopy =>
            "R 8 3 6.5 3.2 1 M 14.5 4.6 H 16 A 1.8 1.8 0 0 1 17.8 6.4 V 9.5 M 17.8 16.5 V 19 A 1.8 1.8 0 0 1 16 20.8 H 6 A 1.8 1.8 0 0 1 4.2 19 V 6.4 A 1.8 1.8 0 0 1 6 4.6 H 8 M 11.5 13 H 20.5 M 17.5 10 L 20.5 13 L 17.5 16",
        MacIconGlyph.ClipboardCheck =>
            "R 8.5 3 7 3.5 1.2 M 15.5 4.8 H 17.5 A 2 2 0 0 1 19.5 6.8 V 19 A 2 2 0 0 1 17.5 21 H 6.5 A 2 2 0 0 1 4.5 19 V 6.8 A 2 2 0 0 1 6.5 4.8 H 8.5 M 9 13.5 L 11.2 15.7 L 15.5 11.4",

        // --- Editing & Formatting ---
        MacIconGlyph.Edit =>
            "M 11 4.5 H 6 A 2 2 0 0 0 4 6.5 V 18 A 2 2 0 0 0 6 20 H 17.5 A 2 2 0 0 0 19.5 18 V 13 M 18.2 3.8 A 1.8 1.8 0 0 1 20.7 6.3 L 12 15 L 8.5 16 L 9.5 12.5 Z",
        MacIconGlyph.Pencil =>
            "M 16.8 3.7 A 2 2 0 0 1 19.6 6.5 L 8 18.1 L 4 19.5 L 5.4 15.5 Z M 14.5 6 L 17.3 8.8",
        MacIconGlyph.PenTool =>
            "M 12 19.5 L 18.5 13 L 21 15.5 L 14.5 22 Z M 17.5 14 L 16 6.5 L 3.5 3.5 L 6.5 16 L 14 17.5 Z M 3.5 3.5 L 10.6 10.6 O 12 12 1.6",
        MacIconGlyph.Eraser =>
            "M 7.5 20 H 20.5 M 4.2 14.8 L 13.2 5.8 A 2 2 0 0 1 16 5.8 L 19.5 9.3 A 2 2 0 0 1 19.5 12.1 L 11.6 20 H 7.5 L 4.2 16.7 A 1.4 1.4 0 0 1 4.2 14.8 Z M 10 9 L 15.5 14.5",
        MacIconGlyph.Copy =>
            "R 8.5 8.5 11.5 11.5 2 M 5.5 15.5 H 5 A 1.8 1.8 0 0 1 3.2 13.7 V 5.5 A 1.8 1.8 0 0 1 5 3.7 H 13.2 A 1.8 1.8 0 0 1 15 5.5 V 6",
        MacIconGlyph.Cut =>
            "O 6.5 6.5 2.5 O 6.5 17.5 2.5 M 8.5 8.2 L 19.5 17.5 M 8.5 15.8 L 19.5 6.5",
        MacIconGlyph.Paste =>
            "R 6.5 3 6.5 3 1 M 13 4.5 H 14.5 A 1.5 1.5 0 0 1 16 6 V 8 M 9.5 19 H 5.5 A 1.5 1.5 0 0 1 4 17.5 V 6 A 1.5 1.5 0 0 1 5.5 4.5 H 6.5 R 11 9.5 9.5 11.5 1.5",
        MacIconGlyph.Trash =>
            "M 4 6.5 H 20 M 9 6.5 V 4.8 A 1.3 1.3 0 0 1 10.3 3.5 H 13.7 A 1.3 1.3 0 0 1 15 4.8 V 6.5 M 6 6.5 L 7 19 A 1.8 1.8 0 0 0 8.8 20.5 H 15.2 A 1.8 1.8 0 0 0 17 19 L 18 6.5 M 10 10.5 V 16.5 M 14 10.5 V 16.5",
        MacIconGlyph.Undo =>
            "M 4.5 9 H 14 A 5.5 5.5 0 0 1 14 20 H 9 M 8.5 5 L 4.5 9 L 8.5 13",
        MacIconGlyph.Redo =>
            "M 19.5 9 H 10 A 5.5 5.5 0 0 0 10 20 H 15 M 15.5 5 L 19.5 9 L 15.5 13",
        MacIconGlyph.RotateCw =>
            "M 20 12 A 8 8 0 1 1 18.5 7.3 M 18.5 3.3 V 7.3 H 14.5",
        MacIconGlyph.RotateCcw =>
            "M 4 12 A 8 8 0 1 0 5.5 7.3 M 5.5 3.3 V 7.3 H 9.5",
        MacIconGlyph.Refresh =>
            "M 5.4 8.2 A 7.6 7.6 0 0 1 19 8.8 M 19 4.5 V 8.8 H 14.7 M 18.6 15.8 A 7.6 7.6 0 0 1 5 15.2 M 5 19.5 V 15.2 H 9.3",
        MacIconGlyph.Sync =>
            "O 12 12 2.2 M 4.8 9.2 A 7.8 7.8 0 0 1 18.6 7.4 M 18.6 4 V 7.4 H 15.2 M 19.2 14.8 A 7.8 7.8 0 0 1 5.4 16.6 M 5.4 20 V 16.6 H 8.8",
        MacIconGlyph.Bold =>
            "M 7 4.5 H 13 A 3.7 3.7 0 0 1 13 11.9 H 7 Z M 7 11.9 H 14 A 3.8 3.8 0 0 1 14 19.5 H 7 Z",
        MacIconGlyph.Italic =>
            "M 10 4.5 H 18 M 6 19.5 H 14 M 14 4.5 L 10 19.5",
        MacIconGlyph.Underline =>
            "M 6.5 4.5 V 11 A 5.5 5.5 0 0 0 17.5 11 V 4.5 M 5 19.5 H 19",
        MacIconGlyph.Strikethrough =>
            "M 4 12 H 20 M 16.2 7.5 C 16.2 5.3 14.2 4 11.8 4 C 9.2 4 7.5 5.4 7.5 7.3 C 7.5 8.8 8.6 9.8 10.5 10.4 M 15.8 14.5 C 16.5 15.2 16.8 16 16.8 16.8 C 16.8 18.8 14.7 20 11.8 20 C 9 20 7.2 18.6 7.2 16.6",
        MacIconGlyph.AlignLeft =>
            "M 4 6 H 20 M 4 10 H 14 M 4 14 H 18 M 4 18 H 12",
        MacIconGlyph.AlignCenter =>
            "M 4 6 H 20 M 7 10 H 17 M 5 14 H 19 M 8 18 H 16",
        MacIconGlyph.AlignRight =>
            "M 4 6 H 20 M 10 10 H 20 M 6 14 H 20 M 12 18 H 20",
        MacIconGlyph.AlignJustify =>
            "M 4 6 H 20 M 4 10 H 20 M 4 14 H 20 M 4 18 H 20",
        MacIconGlyph.List =>
            "O 5 6.5 0.9 O 5 12 0.9 O 5 17.5 0.9 M 9 6.5 H 20 M 9 12 H 20 M 9 17.5 H 20",
        MacIconGlyph.ListOrdered =>
            "M 4.5 5.5 L 5.8 4.5 V 8.5 M 4.2 11.2 C 4.5 10.4 6.5 10.4 6.5 11.6 C 6.5 12.6 4.2 13.5 4.2 14.2 H 6.8 M 4.3 16.5 H 6.4 L 5.2 18 C 6.8 18 6.8 20 4.3 19.6 M 10 6.5 H 20 M 10 12.2 H 20 M 10 18 H 20",
        MacIconGlyph.ListChecks =>
            "M 4 7 L 5.5 8.5 L 8.5 5.5 M 4 13 L 5.5 14.5 L 8.5 11.5 M 11 7 H 20 M 11 13 H 20 M 11 18.5 H 20 O 5.5 18.5 1",
        MacIconGlyph.Indent =>
            "M 4 6 H 20 M 10 10 H 20 M 10 14 H 20 M 4 18 H 20 M 4 9.5 L 7 12 L 4 14.5",
        MacIconGlyph.Outdent =>
            "M 4 6 H 20 M 10 10 H 20 M 10 14 H 20 M 4 18 H 20 M 7 9.5 L 4 12 L 7 14.5",
        MacIconGlyph.Quote =>
            "M 10 7.5 H 5.5 A 1.5 1.5 0 0 0 4 9 V 12.5 A 1.5 1.5 0 0 0 5.5 14 H 8.5 C 8.5 16.2 7.2 17.5 5 18 M 20 7.5 H 15.5 A 1.5 1.5 0 0 0 14 9 V 12.5 A 1.5 1.5 0 0 0 15.5 14 H 18.5 C 18.5 16.2 17.2 17.5 15 18",
        MacIconGlyph.Heading =>
            "M 6.5 4.5 V 19.5 M 17.5 4.5 V 19.5 M 6.5 12 H 17.5",
        MacIconGlyph.Type =>
            "M 5 7 V 4.5 H 19 V 7 M 12 4.5 V 19.5 M 9 19.5 H 15",
        MacIconGlyph.Hash =>
            "M 4.5 9 H 19.5 M 4.5 15 H 19.5 M 10 4 L 8 20 M 16 4 L 14 20",
        MacIconGlyph.Link =>
            "M 10.2 13.8 A 4.2 4.2 0 0 0 16.1 13.8 L 18.6 11.3 A 4.2 4.2 0 0 0 12.7 5.4 L 11.2 6.9 M 13.8 10.2 A 4.2 4.2 0 0 0 7.9 10.2 L 5.4 12.7 A 4.2 4.2 0 0 0 11.3 18.6 L 12.8 17.1",
        MacIconGlyph.Unlink =>
            "M 16.8 13 L 18.6 11.2 A 4.2 4.2 0 0 0 12.7 5.3 L 11 7 M 7.2 11 L 5.4 12.8 A 4.2 4.2 0 0 0 11.3 18.7 L 13 17 M 8 4.5 V 7.5 M 4.5 8 H 7.5 M 16 19.5 V 16.5 M 19.5 16 H 16.5",
        MacIconGlyph.Crop =>
            "M 7 3.5 V 15 A 2 2 0 0 0 9 17 H 20.5 M 3.5 7 H 15 A 2 2 0 0 1 17 9 V 20.5",
        MacIconGlyph.Scissors =>
            "O 7 17.5 2.5 O 17 17.5 2.5 M 8.8 15.6 L 15.5 4.5 M 15.2 15.6 L 8.5 4.5 O 12 11.2 0.7",
        MacIconGlyph.Wand =>
            "M 4.5 19.5 L 15 9 M 12.5 11.5 L 14.5 13.5 M 16.5 3.5 V 6 M 16.5 10 V 12.5 M 12 8 H 14.5 M 18.5 8 H 21 M 19.2 5.3 L 18 6.5 M 13.8 5.3 L 15 6.5",
        MacIconGlyph.Brush =>
            "M 19.5 4.5 C 20.2 5.2 20.2 6.4 19.5 7.2 L 11.8 14.9 L 9.1 12.2 L 16.8 4.5 C 17.6 3.8 18.8 3.8 19.5 4.5 Z M 9.1 12.2 C 7.2 12.2 5.5 13.6 5.5 15.8 C 5.5 17.4 4.4 18.6 3.5 19.5 C 5.5 20.2 8.2 20.2 9.9 18.5 C 11.2 17.2 11.8 16 11.8 14.9",
        MacIconGlyph.Pipette =>
            "M 19.6 4.4 A 2.1 2.1 0 0 0 16.6 4.4 L 14.2 6.8 L 17.2 9.8 L 19.6 7.4 A 2.1 2.1 0 0 0 19.6 4.4 Z M 12.6 5.4 L 18.6 11.4 M 13.4 7.6 L 6 15 L 4.5 19.5 L 9 18 L 16.4 10.6",
        MacIconGlyph.Highlighter =>
            "M 9 12 L 15.5 5.5 A 2 2 0 0 1 18.3 5.5 L 19.8 7 A 2 2 0 0 1 19.8 9.8 L 13.3 16.3 Z M 9 12 L 6 15 L 5 18.5 L 8.5 17.5 L 13.3 16.3 M 4 20.5 H 18",

        // --- Media & Controls ---
        MacIconGlyph.Play =>
            "M 7 4.8 L 19.5 12 L 7 19.2 Z",
        MacIconGlyph.Pause =>
            "R 6 4.5 4 15 1.2 R 14 4.5 4 15 1.2",
        MacIconGlyph.Stop =>
            "R 5.5 5.5 13 13 2",
        MacIconGlyph.SkipBack =>
            "M 6 5.5 V 18.5 M 18 5.5 L 9.5 12 L 18 18.5 Z",
        MacIconGlyph.SkipForward =>
            "M 6 5.5 L 14.5 12 L 6 18.5 Z M 18 5.5 V 18.5",
        MacIconGlyph.Rewind =>
            "M 11.5 6 L 4 12 L 11.5 18 Z M 20 6 L 12.5 12 L 20 18 Z",
        MacIconGlyph.FastForward =>
            "M 4 6 L 11.5 12 L 4 18 Z M 12.5 6 L 20 12 L 12.5 18 Z",
        MacIconGlyph.Volume =>
            "M 13.5 5.5 L 8.5 9.5 H 5 A 1 1 0 0 0 4 10.5 V 13.5 A 1 1 0 0 0 5 14.5 H 8.5 L 13.5 18.5 Z",
        MacIconGlyph.Volume1 =>
            "M 11.5 5.5 L 7 9.5 H 4.5 A 1 1 0 0 0 3.5 10.5 V 13.5 A 1 1 0 0 0 4.5 14.5 H 7 L 11.5 18.5 Z M 15.5 9 A 4.2 4.2 0 0 1 15.5 15",
        MacIconGlyph.Volume2 =>
            "M 11 5.5 L 6.5 9.5 H 4 A 1 1 0 0 0 3 10.5 V 13.5 A 1 1 0 0 0 4 14.5 H 6.5 L 11 18.5 Z M 14.8 9 A 4.2 4.2 0 0 1 14.8 15 M 17.8 6.5 A 7.8 7.8 0 0 1 17.8 17.5",
        MacIconGlyph.VolumeMute =>
            "M 11.5 5.5 L 7 9.5 H 4.5 A 1 1 0 0 0 3.5 10.5 V 13.5 A 1 1 0 0 0 4.5 14.5 H 7 L 11.5 18.5 Z M 15.5 9.5 L 20.5 14.5 M 20.5 9.5 L 15.5 14.5",
        MacIconGlyph.Mic =>
            "R 9 3 6 10.5 3 M 5.5 11 A 6.5 6.5 0 0 0 18.5 11 M 12 17.5 V 21 M 8.5 21 H 15.5",
        MacIconGlyph.MicOff =>
            "M 9 9 V 10.5 A 3 3 0 0 0 14.1 12.6 M 9 5.5 A 3 3 0 0 1 15 6 V 10 M 18.5 11 A 6.5 6.5 0 0 1 17.4 14.6 M 5.5 11 A 6.5 6.5 0 0 0 15.5 16.5 M 12 17.5 V 21 M 8.5 21 H 15.5 M 3.5 3.5 L 20.5 20.5",
        MacIconGlyph.Headphones =>
            "M 4 14 V 12 A 8 8 0 0 1 20 12 V 14 R 3.5 13.5 3.5 6 1.5 R 17 13.5 3.5 6 1.5",
        MacIconGlyph.Speaker =>
            "R 5 3 14 18 2 O 12 7.5 1.2 O 12 14.5 3.5",
        MacIconGlyph.Music =>
            "M 9 17.5 V 6 L 19 4 V 15.5 M 9 9.5 L 19 7.5 O 6.8 17.5 2.2 O 16.8 15.5 2.2",
        MacIconGlyph.Video =>
            "R 3 6.5 13 11 2 M 16 10.2 L 21 7.2 V 16.8 L 16 13.8 Z",
        MacIconGlyph.VideoOff =>
            "M 16 10.2 L 21 7.2 V 16.8 L 16 13.8 M 10.5 6.5 H 14 A 2 2 0 0 1 16 8.5 V 11.5 M 15.8 15.8 A 2 2 0 0 1 14 17.5 H 5 A 2 2 0 0 1 3 15.5 V 8.5 A 2 2 0 0 1 5 6.5 H 6.5 M 3.5 3.5 L 20.5 20.5",
        MacIconGlyph.Camera =>
            "M 4 8.5 A 2 2 0 0 1 6 6.5 H 8 L 9.5 4.5 H 14.5 L 16 6.5 H 18 A 2 2 0 0 1 20 8.5 V 17.5 A 2 2 0 0 1 18 19.5 H 6 A 2 2 0 0 1 4 17.5 Z O 12 13 3.2",
        MacIconGlyph.CameraOff =>
            "M 3.5 3.5 L 20.5 20.5 M 10 4.5 H 14.5 L 16 6.5 H 18 A 2 2 0 0 1 20 8.5 V 16.5 M 16.8 19.5 H 6 A 2 2 0 0 1 4 17.5 V 8.5 A 2 2 0 0 1 6 6.5 H 7 M 9.8 10.8 A 3.2 3.2 0 0 0 14.2 15.2",
        MacIconGlyph.Image =>
            "R 3.5 4 17 16 2 O 8.5 9 1.6 M 20.5 15.5 L 15.8 10.8 L 6.5 20",
        MacIconGlyph.Film =>
            "R 3.5 4 17 16 2 M 7.5 4 V 20 M 16.5 4 V 20 M 3.5 8 H 7.5 M 3.5 12 H 20.5 M 3.5 16 H 7.5 M 16.5 8 H 20.5 M 16.5 16 H 20.5",
        MacIconGlyph.Cast =>
            "M 3.5 8.5 V 6 A 2 2 0 0 1 5.5 4 H 18.5 A 2 2 0 0 1 20.5 6 V 18 A 2 2 0 0 1 18.5 20 H 15 M 3.5 12 A 8 8 0 0 1 11.5 20 M 3.5 16 A 4 4 0 0 1 7.5 20 O 4.2 19.3 0.7",
        MacIconGlyph.AirPlay =>
            "M 6 17 H 5 A 2 2 0 0 1 3 15 V 6 A 2 2 0 0 1 5 4 H 19 A 2 2 0 0 1 21 6 V 15 A 2 2 0 0 1 19 17 H 18 M 12 14 L 16.5 20 H 7.5 Z",
        MacIconGlyph.Repeat =>
            "M 16.5 4 L 20 7.5 L 16.5 11 M 4 11.5 V 9.5 A 2 2 0 0 1 6 7.5 H 20 M 7.5 20 L 4 16.5 L 7.5 13 M 20 12.5 V 14.5 A 2 2 0 0 1 18 16.5 H 4",
        MacIconGlyph.Shuffle =>
            "M 16 4.5 H 20 V 8.5 M 4 19.5 L 20 4.5 M 16 19.5 H 20 V 15.5 M 14.5 14 L 20 19.5 M 4 4.5 L 9.5 10",
        MacIconGlyph.Radio =>
            "O 12 12 2 M 8.5 8.5 A 5 5 0 0 0 8.5 15.5 M 15.5 8.5 A 5 5 0 0 1 15.5 15.5 M 5.6 5.6 A 9 9 0 0 0 5.6 18.4 M 18.4 5.6 A 9 9 0 0 1 18.4 18.4",
        MacIconGlyph.Disc =>
            "O 12 12 9 O 12 12 2.8",

        // --- Communication & People ---
        MacIconGlyph.Mail =>
            "R 3 5 18 14 2 M 3.5 7 L 12 13 L 20.5 7",
        MacIconGlyph.MailOpen =>
            "M 20.5 10.5 V 18 A 2 2 0 0 1 18.5 20 H 5.5 A 2 2 0 0 1 3.5 18 V 10.5 L 10.9 5.1 A 2 2 0 0 1 13.1 5.1 Z M 3.5 10.5 L 12 15.5 L 20.5 10.5",
        MacIconGlyph.Send =>
            "M 20.5 3.5 L 11 13 M 20.5 3.5 L 14 20.5 L 10.5 13.5 L 3.5 10 Z",
        MacIconGlyph.MessageCircle =>
            "M 7.8 19.5 A 8.5 8.5 0 1 0 4.5 16.2 L 3.5 20.5 Z",
        MacIconGlyph.MessageSquare =>
            "M 20 14.5 A 2 2 0 0 1 18 16.5 H 8 L 4 20.5 V 6 A 2 2 0 0 1 6 4 H 18 A 2 2 0 0 1 20 6 Z",
        MacIconGlyph.Phone =>
            "M 5.2 3.5 H 7.5 A 1.4 1.4 0 0 1 8.9 4.7 L 9.6 8 A 1.4 1.4 0 0 1 9.2 9.3 L 7.7 10.8 C 9 13.4 11.1 15.5 13.7 16.8 L 15.2 15.3 A 1.4 1.4 0 0 1 16.5 14.9 L 19.8 15.6 A 1.4 1.4 0 0 1 21 17 V 19 A 1.8 1.8 0 0 1 19 20.8 C 10.8 20.1 4.4 13.7 3.7 5.5 A 1.8 1.8 0 0 1 5.2 3.5 Z",
        MacIconGlyph.PhoneCall =>
            "M 5.2 3.5 H 7.5 A 1.4 1.4 0 0 1 8.9 4.7 L 9.6 8 A 1.4 1.4 0 0 1 9.2 9.3 L 7.7 10.8 C 9 13.4 11.1 15.5 13.7 16.8 L 15.2 15.3 A 1.4 1.4 0 0 1 16.5 14.9 L 19.8 15.6 A 1.4 1.4 0 0 1 21 17 V 19 A 1.8 1.8 0 0 1 19 20.8 C 10.8 20.1 4.4 13.7 3.7 5.5 A 1.8 1.8 0 0 1 5.2 3.5 Z M 14 6 A 4 4 0 0 1 18 10 M 14 3 A 7 7 0 0 1 21 10",
        MacIconGlyph.PhoneOff =>
            "M 3.5 3.5 L 20.5 20.5 M 9.5 7.5 L 9 4.7 A 1.4 1.4 0 0 0 7.5 3.5 H 5.2 A 1.8 1.8 0 0 0 3.7 5.5 C 4.4 13.7 10.8 20.1 19 20.8 A 1.8 1.8 0 0 0 20.5 19.8 M 14 14.2 L 15.2 15.3 A 1.4 1.4 0 0 1 16.5 14.9 L 19.8 15.6 A 1.4 1.4 0 0 1 21 17 V 18",
        MacIconGlyph.User =>
            "O 12 7.5 3.8 M 4.8 20.2 C 4.8 16.2 8 13.8 12 13.8 C 16 13.8 19.2 16.2 19.2 20.2",
        MacIconGlyph.UserPlus =>
            "O 9.5 7.5 3.6 M 3.5 20 C 3.5 16.2 6.2 14 9.5 14 C 12.8 14 15.5 16.2 15.5 20 M 18.5 8.5 V 14.5 M 15.5 11.5 H 21.5",
        MacIconGlyph.UserMinus =>
            "O 9.5 7.5 3.6 M 3.5 20 C 3.5 16.2 6.2 14 9.5 14 C 12.8 14 15.5 16.2 15.5 20 M 15.5 11.5 H 21.5",
        MacIconGlyph.UserCheck =>
            "O 9.5 7.5 3.6 M 3.5 20 C 3.5 16.2 6.2 14 9.5 14 C 12.8 14 15.5 16.2 15.5 20 M 15.5 11.8 L 17.5 13.8 L 21.2 9.8",
        MacIconGlyph.Users =>
            "O 9 7.8 3.5 M 3 20 C 3 16.3 5.7 14.2 9 14.2 C 12.3 14.2 15 16.3 15 20 M 15.5 4.8 A 3.2 3.2 0 0 1 15.5 11 M 17.2 14.5 C 19.6 15.1 21 17 21 20",
        MacIconGlyph.Contact =>
            "R 4.5 3.5 15 17 2 O 12 9.5 2.5 M 8 17.5 C 8 15.2 9.8 13.8 12 13.8 C 14.2 13.8 16 15.2 16 17.5 M 3 8 H 4.5 M 3 12 H 4.5 M 3 16 H 4.5",
        MacIconGlyph.AtSign =>
            "O 12 12 3.6 M 15.6 8.4 V 13.2 A 2.4 2.4 0 0 0 20.4 13.2 V 12 A 8.4 8.4 0 1 0 16 19.4",
        MacIconGlyph.Share =>
            "M 12 3 V 14.5 M 8.5 6.5 L 12 3 L 15.5 6.5 M 8 9 H 6 A 2 2 0 0 0 4 11 V 18.5 A 2 2 0 0 0 6 20.5 H 18 A 2 2 0 0 0 20 18.5 V 11 A 2 2 0 0 0 18 9 H 16",
        MacIconGlyph.Share2 =>
            "O 17.5 5.5 2.5 O 6.5 12 2.5 O 17.5 18.5 2.5 M 8.7 13.3 L 15.3 17.2 M 15.3 6.8 L 8.7 10.7",
        MacIconGlyph.ThumbsUp =>
            "M 7 11 V 20 M 4 11 H 7 V 20 H 4 A 1 1 0 0 1 3 19 V 12 A 1 1 0 0 1 4 11 Z M 7 11 L 11 4.5 A 1.8 1.8 0 0 1 14 5.8 V 9.5 H 18.5 A 2 2 0 0 1 20.4 12 L 19.2 18 A 2 2 0 0 1 17.2 20 H 7",
        MacIconGlyph.ThumbsDown =>
            "M 7 13 V 4 M 4 13 H 7 V 4 H 4 A 1 1 0 0 0 3 5 V 12 A 1 1 0 0 0 4 13 Z M 7 13 L 11 19.5 A 1.8 1.8 0 0 0 14 18.2 V 14.5 H 18.5 A 2 2 0 0 0 20.4 12 L 19.2 6 A 2 2 0 0 0 17.2 4 H 7",
        MacIconGlyph.Heart =>
            "M 12 20.2 C 12 20.2 3.5 14.8 3.5 8.8 C 3.5 5.8 5.8 3.8 8.4 3.8 C 10.1 3.8 11.4 4.7 12 6 C 12.6 4.7 13.9 3.8 15.6 3.8 C 18.2 3.8 20.5 5.8 20.5 8.8 C 20.5 14.8 12 20.2 12 20.2 Z",
        MacIconGlyph.HeartFilled =>
            "M 12 20.2 C 12 20.2 3.5 14.8 3.5 8.8 C 3.5 5.8 5.8 3.8 8.4 3.8 C 10.1 3.8 11.4 4.7 12 6 C 12.6 4.7 13.9 3.8 15.6 3.8 C 18.2 3.8 20.5 5.8 20.5 8.8 C 20.5 14.8 12 20.2 12 20.2 Z",
        MacIconGlyph.Star =>
            "M 12 3 L 14.8 8.7 L 21 9.6 L 16.5 14 L 17.6 20.2 L 12 17.2 L 6.4 20.2 L 7.5 14 L 3 9.6 L 9.2 8.7 Z",
        MacIconGlyph.StarFilled =>
            "M 12 3 L 14.8 8.7 L 21 9.6 L 16.5 14 L 17.6 20.2 L 12 17.2 L 6.4 20.2 L 7.5 14 L 3 9.6 L 9.2 8.7 Z",
        MacIconGlyph.Bookmark =>
            "M 6 5 A 2 2 0 0 1 8 3 H 16 A 2 2 0 0 1 18 5 V 20.5 L 12 16.5 L 6 20.5 Z",
        MacIconGlyph.BookmarkFilled =>
            "M 6 5 A 2 2 0 0 1 8 3 H 16 A 2 2 0 0 1 18 5 V 20.5 L 12 16.5 L 6 20.5 Z",
        MacIconGlyph.Flag =>
            "M 5 21 V 4 M 5 4.5 C 8 3 11 6 14 4.5 C 16 3.5 18 3.8 19.5 4.5 V 13.5 C 18 12.8 16 12.5 14 13.5 C 11 15 8 12 5 13.5",
        MacIconGlyph.BellOff =>
            "M 3.5 3.5 L 20.5 20.5 M 10 19.6 Q 12 21.6 14 19.6 M 9.5 4.2 A 6 6 0 0 1 18 9.5 C 18 11.2 18.3 12.6 18.8 13.8 M 6 9.5 C 6 14.5 4 16.5 3.5 17.5 H 15.5",
        MacIconGlyph.BellRing =>
            "M 18 9.5 C 18 6.2 15.3 4 12 4 C 8.7 4 6 6.2 6 9.5 C 6 14.2 4.3 16.2 3.8 17.2 H 20.2 C 19.7 16.2 18 14.2 18 9.5 Z M 9.8 19.5 Q 12 21.5 14.2 19.5 M 3.5 7.5 A 9.5 9.5 0 0 1 6.2 3.5 M 20.5 7.5 A 9.5 9.5 0 0 0 17.8 3.5",
        MacIconGlyph.Megaphone =>
            "M 4 11 V 13 A 2 2 0 0 0 6 15 H 9 L 18.5 19.2 V 4.8 L 9 9 H 6 A 2 2 0 0 0 4 11 Z M 7.5 15 L 9 20 A 1.2 1.2 0 0 0 11.3 19.6 L 10.5 15",
        MacIconGlyph.Rss =>
            "O 5.8 18.2 1.3 M 4.5 11.5 A 8 8 0 0 1 12.5 19.5 M 4.5 4.5 A 15 15 0 0 1 19.5 19.5",

        // --- Developer & Technical ---
        MacIconGlyph.Code =>
            "M 8.5 7 L 3.5 12 L 8.5 17 M 15.5 7 L 20.5 12 L 15.5 17",
        MacIconGlyph.Code2 =>
            "M 7.5 7.5 L 3 12 L 7.5 16.5 M 16.5 7.5 L 21 12 L 16.5 16.5 M 13.8 5 L 10.2 19",
        MacIconGlyph.Terminal =>
            "M 4.5 17 L 10.5 11 L 4.5 5 M 12 19 H 20",
        MacIconGlyph.Command =>
            "M 15 9 V 15 H 9 V 9 Z M 9 9 H 6.5 A 2.5 2.5 0 1 1 9 6.5 Z M 15 9 V 6.5 A 2.5 2.5 0 1 1 17.5 9 Z M 15 15 H 17.5 A 2.5 2.5 0 1 1 15 17.5 Z M 9 15 V 17.5 A 2.5 2.5 0 1 1 6.5 15 Z",
        MacIconGlyph.Braces =>
            "M 8.5 4.5 H 7.5 A 2 2 0 0 0 5.5 6.5 V 9.5 A 2 2 0 0 1 3.5 11.5 V 12.5 A 2 2 0 0 1 5.5 14.5 V 17.5 A 2 2 0 0 0 7.5 19.5 H 8.5 M 15.5 4.5 H 16.5 A 2 2 0 0 1 18.5 6.5 V 9.5 A 2 2 0 0 0 20.5 11.5 V 12.5 A 2 2 0 0 0 18.5 14.5 V 17.5 A 2 2 0 0 1 16.5 19.5 H 15.5",
        MacIconGlyph.Brackets =>
            "M 9 4.5 H 5.5 V 19.5 H 9 M 15 4.5 H 18.5 V 19.5 H 15",
        MacIconGlyph.Bug =>
            "M 9 5.5 A 3 3 0 0 1 15 5.5 V 8.5 H 9 Z M 7.5 8.5 H 16.5 V 14.5 A 4.5 4.5 0 0 1 7.5 14.5 Z M 12 8.5 V 19 M 8.5 3.5 L 10 5 M 15.5 3.5 L 14 5 M 4 10 L 7.5 11 M 20 10 L 16.5 11 M 3.5 14 H 7.5 M 16.5 14 H 20.5 M 4.5 18 L 8 16.5 M 19.5 18 L 16 16.5",
        MacIconGlyph.GitBranch =>
            "O 6.5 6 2.2 O 17.5 6 2.2 O 6.5 18 2.2 M 6.5 8.2 V 15.8 M 17.5 8.2 C 17.5 13 6.5 11.5 6.5 15.8",
        MacIconGlyph.GitCommit =>
            "O 12 12 3.2 M 3.5 12 H 8.8 M 15.2 12 H 20.5",
        MacIconGlyph.GitMerge =>
            "O 6.5 6 2.2 O 17.5 18 2.2 O 6.5 18 2.2 M 6.5 8.2 V 15.8 M 6.5 8.2 C 6.5 13.5 12 18 15.3 18",
        MacIconGlyph.GitPullRequest =>
            "O 6.5 6 2.2 O 6.5 18 2.2 O 17.5 18 2.2 M 6.5 8.2 V 15.8 M 17.5 15.8 V 9 A 3 3 0 0 0 14.5 6 H 12.5 M 14.5 3.8 L 12 6 L 14.5 8.2",
        MacIconGlyph.GitCompare =>
            "O 6.5 6 2.2 O 17.5 18 2.2 M 13 6 H 15.5 A 2 2 0 0 1 17.5 8 V 15.8 M 15 4 L 13 6 L 15 8 M 11 18 H 8.5 A 2 2 0 0 1 6.5 16 V 8.2 M 9 16 L 11 18 L 9 20",
        MacIconGlyph.Database =>
            "E 12 6 7.5 2.8 M 4.5 6 V 18 A 7.5 2.8 0 0 0 19.5 18 V 6 M 4.5 12 A 7.5 2.8 0 0 0 19.5 12",
        MacIconGlyph.Server =>
            "R 3.5 4 17 6.8 1.8 R 3.5 13.2 17 6.8 1.8 O 7 7.4 0.8 O 7 16.6 0.8 M 11 7.4 H 17 M 11 16.6 H 17",
        MacIconGlyph.Cpu =>
            "R 6 6 12 12 2 R 9.5 9.5 5 5 0.8 M 9 3 V 6 M 12 3 V 6 M 15 3 V 6 M 9 18 V 21 M 12 18 V 21 M 15 18 V 21 M 3 9 H 6 M 3 12 H 6 M 3 15 H 6 M 18 9 H 21 M 18 12 H 21 M 18 15 H 21",
        MacIconGlyph.MemoryStick =>
            "R 3 7.5 18 8.5 1.5 M 6.5 10.5 V 13 M 10 10.5 V 13 M 14 10.5 V 13 M 17.5 10.5 V 13 M 6 16 V 18.5 M 9 16 V 18.5 M 15 16 V 18.5 M 18 16 V 18.5",
        MacIconGlyph.Chip =>
            "R 7 4 10 16 1.8 M 10 4 A 2 2 0 0 0 14 4 M 4 7.5 H 7 M 4 12 H 7 M 4 16.5 H 7 M 17 7.5 H 20 M 17 12 H 20 M 17 16.5 H 20",
        MacIconGlyph.HardDriveDownload =>
            "M 12 3.5 V 11.5 M 9 8.5 L 12 11.5 L 15 8.5 R 3.5 13.5 17 6.5 1.8 O 7 16.8 0.8 O 10.2 16.8 0.8",
        MacIconGlyph.Cloud =>
            "M 7 18.5 H 17.5 A 4 4 0 0 0 18.3 10.6 A 5.5 5.5 0 0 0 7.7 9.2 A 4.8 4.8 0 0 0 7 18.5 Z",
        MacIconGlyph.CloudUpload =>
            "M 6.5 18 A 4.6 4.6 0 0 1 7.6 9 A 5.6 5.6 0 0 1 18.2 10.5 A 3.9 3.9 0 0 1 17.5 18 M 12 13 V 21 M 9 16 L 12 13 L 15 16",
        MacIconGlyph.CloudDownload =>
            "M 6.5 18 A 4.6 4.6 0 0 1 7.6 9 A 5.6 5.6 0 0 1 18.2 10.5 A 3.9 3.9 0 0 1 17.5 18 M 12 13 V 21 M 9 18 L 12 21 L 15 18",
        MacIconGlyph.CloudOff =>
            "M 3.5 3.5 L 20.5 20.5 M 16.2 18 H 7 A 4.6 4.6 0 0 1 6.5 9 M 9.5 6.2 A 5.6 5.6 0 0 1 18.2 10.5 A 3.9 3.9 0 0 1 19.6 17",
        MacIconGlyph.CloudCheck =>
            "M 6.5 18 A 4.6 4.6 0 0 1 7.6 9 A 5.6 5.6 0 0 1 18.2 10.5 A 3.9 3.9 0 0 1 17.5 18 M 9 16.5 L 11.2 18.7 L 15.5 14.4",
        MacIconGlyph.Globe =>
            "O 12 12 9 E 12 12 4 9 M 3 12 H 21",
        MacIconGlyph.Wifi =>
            "O 12 18.5 1 M 8.8 15.2 A 4.6 4.6 0 0 1 15.2 15.2 M 6 12.2 A 8.5 8.5 0 0 1 18 12.2 M 3.2 9.2 A 12.5 12.5 0 0 1 20.8 9.2",
        MacIconGlyph.WifiOff =>
            "M 3.5 3.5 L 20.5 20.5 O 12 18.5 1 M 8.8 15.2 A 4.6 4.6 0 0 1 13.5 14.3 M 6 12.2 A 8.5 8.5 0 0 1 10.5 9.8 M 14.8 10.1 A 8.5 8.5 0 0 1 18 12.2 M 12.2 6.8 A 12.5 12.5 0 0 1 20.8 9.2 M 3.2 9.2 A 12.5 12.5 0 0 1 6.5 7.4",
        MacIconGlyph.Bluetooth =>
            "M 7 7.5 L 17 16.5 L 12 20.5 V 3.5 L 17 7.5 L 7 16.5",
        MacIconGlyph.Usb =>
            "M 12 18.2 V 4.5 M 10 6.5 L 12 3.8 L 14 6.5 M 12 15 L 7.5 12.5 V 9.5 M 12 13 L 16.5 10.5 V 8.5 O 12 19.5 1.4 R 6.3 7 2.4 2.4 0.4 O 16.5 7.2 1.3",
        MacIconGlyph.Plug =>
            "M 9 3.5 V 7.5 M 15 3.5 V 7.5 M 6.5 7.5 H 17.5 V 11.5 A 5.5 5.5 0 0 1 6.5 11.5 Z M 12 17 V 21",
        MacIconGlyph.Webhook =>
            "O 12 6.5 2 O 6.5 16.5 2 O 17.5 16.5 2 M 13.8 7.5 L 17.5 14.5 M 15.5 16.5 H 8.5 M 7.5 14.8 L 10.8 8.3 M 9.5 4.2 A 3.8 3.8 0 0 1 15.6 5.5 M 4 14.5 A 3.8 3.8 0 0 0 7.8 20.2 M 16.2 20.2 A 3.8 3.8 0 0 0 20.5 15",
        MacIconGlyph.Key =>
            "O 7.8 16.2 3.8 M 10.5 13.5 L 19.8 4.2 M 16.5 7.5 L 19 10 M 19 5 L 21 7",
        MacIconGlyph.Api =>
            "R 3.5 6 17 12 2.5 M 7 15 L 8.5 9 L 10 15 M 7.4 13.2 H 9.6 M 12.2 15 V 9 H 13.8 A 1.6 1.6 0 0 1 13.8 12.2 H 12.2 M 17.2 9 V 15",
        MacIconGlyph.Binary =>
            "R 5.5 4.5 4.2 6 2.1 M 15.5 4.5 H 17.2 V 10.5 M 15.2 10.5 H 19 M 6.2 13.5 H 7.9 V 19.5 M 5.9 19.5 H 9.7 R 14.3 13.5 4.2 6 2.1",
        MacIconGlyph.Regex =>
            "M 15 4 V 14 M 10.7 6.5 L 19.3 11.5 M 19.3 6.5 L 10.7 11.5 R 4.5 14.5 4.5 4.5 1.2",
        MacIconGlyph.Package =>
            "M 12 3 L 20 7.5 V 16.5 L 12 21 L 4 16.5 V 7.5 Z M 12 12 L 20 7.5 M 12 12 V 21 M 12 12 L 4 7.5 M 8 5.25 L 16 9.75",
        MacIconGlyph.Box =>
            "M 12 3 L 20 7.5 V 16.5 L 12 21 L 4 16.5 V 7.5 Z M 12 12 L 20 7.5 M 12 12 V 21 M 12 12 L 4 7.5",
        MacIconGlyph.Boxes =>
            "M 12 2.5 L 16.5 5 V 10 L 12 12.5 L 7.5 10 V 5 Z M 12 7.5 L 16.5 5 M 12 7.5 V 12.5 M 12 7.5 L 7.5 5 M 7.5 10 L 3 12.5 V 17.5 L 7.5 20 L 12 17.5 V 12.5 M 7.5 15 L 3 12.5 M 7.5 15 V 20 M 7.5 15 L 12 12.5 M 16.5 10 L 21 12.5 V 17.5 L 16.5 20 L 12 17.5 M 16.5 15 L 21 12.5 M 16.5 15 V 20 M 16.5 15 L 12 12.5",
        MacIconGlyph.Container =>
            "R 3 6.5 18 11 1.5 M 7.5 6.5 V 17.5 M 12 6.5 V 17.5 M 16.5 6.5 V 17.5 M 5.5 4 H 18.5 M 5.5 20 H 18.5",
        MacIconGlyph.Workflow =>
            "R 3.5 4 6.5 6.5 1.5 R 14 13.5 6.5 6.5 1.5 M 6.8 10.5 V 14.5 A 2 2 0 0 0 8.8 16.5 H 14 M 10 7.2 H 15.2 A 2 2 0 0 1 17.2 9.2 V 13.5",

        // --- Security & Status ---
        MacIconGlyph.Lock =>
            "R 5 10.5 14 10 2 M 8 10.5 V 7.5 A 4 4 0 0 1 16 7.5 V 10.5 O 12 15.5 1",
        MacIconGlyph.Unlock =>
            "R 5 10.5 14 10 2 M 8 10.5 V 7.5 A 4 4 0 0 1 15.6 5.8 O 12 15.5 1",
        MacIconGlyph.KeyRound =>
            "O 7.5 12 4 M 11.5 12 H 20.5 M 17 12 V 15.5 M 20.5 12 V 14.5",
        MacIconGlyph.Fingerprint =>
            "M 12 10.5 A 2 2 0 0 0 10 12.5 C 10 15.5 9.5 17.5 8.5 19.5 M 14 13 C 14 16 13.4 18.2 12.2 20.5 M 17.5 12.5 A 5.5 5.5 0 0 0 6.5 12.5 C 6.5 14.8 6.2 16.5 5.2 18 M 17.5 12.5 C 17.5 15.5 17 17.8 16 19.8 M 20.2 10.2 A 8.5 8.5 0 0 0 3.8 10.2 M 4.2 14 C 4.2 14.8 4 15.6 3.7 16.3",
        MacIconGlyph.ShieldCheck =>
            "M 12 2.8 L 19.5 5.8 V 11.8 C 19.5 16.6 16.2 19.8 12 21.4 C 7.8 19.8 4.5 16.6 4.5 11.8 V 5.8 Z M 9 12.2 L 11.2 14.4 L 15.5 9.8",
        MacIconGlyph.ShieldAlert =>
            "M 12 2.8 L 19.5 5.8 V 11.8 C 19.5 16.6 16.2 19.8 12 21.4 C 7.8 19.8 4.5 16.6 4.5 11.8 V 5.8 Z M 12 8.2 V 13 O 12 15.8 0.7",
        MacIconGlyph.ShieldOff =>
            "M 3.5 3.5 L 20.5 20.5 M 12 2.8 L 19.5 5.8 V 11.8 C 19.5 13.3 19.1 14.7 18.5 16 M 16.2 18.8 C 15 19.9 13.6 20.8 12 21.4 C 7.8 19.8 4.5 16.6 4.5 11.8 V 6.2 M 6.8 4.9 L 12 2.8",
        MacIconGlyph.Eye =>
            "M 2.5 12 C 5 7 8.5 5.5 12 5.5 C 15.5 5.5 19 7 21.5 12 C 19 17 15.5 18.5 12 18.5 C 8.5 18.5 5 17 2.5 12 Z O 12 12 3",
        MacIconGlyph.EyeOff =>
            "M 3.5 3.5 L 20.5 20.5 M 10 6 C 10.7 5.7 11.3 5.5 12 5.5 C 15.5 5.5 19 7 21.5 12 C 20.6 13.8 19.5 15.2 18.2 16.2 M 14.8 17.8 C 13.9 18.3 13 18.5 12 18.5 C 8.5 18.5 5 17 2.5 12 C 3.5 10 4.8 8.4 6.4 7.3 M 9.9 9.9 A 3 3 0 0 0 14.1 14.1",
        MacIconGlyph.CheckCircle =>
            "O 12 12 9 M 8.5 12.2 L 10.8 14.5 L 15.8 9.5",
        MacIconGlyph.XCircle =>
            "O 12 12 9 M 9 9 L 15 15 M 15 9 L 9 15",
        MacIconGlyph.AlertCircle =>
            "O 12 12 9 M 12 8 V 13 O 12 16 0.7",
        MacIconGlyph.HelpCircle =>
            "O 12 12 9 M 9.5 9.2 A 2.6 2.6 0 0 1 14.5 10 C 14.5 11.8 12 12.2 12 13.8 O 12 16.6 0.7",
        MacIconGlyph.InfoCircle =>
            "O 12 12 9 M 10.8 11 H 12.2 V 16.5 M 10.5 16.5 H 13.8 O 12 7.5 0.8",
        MacIconGlyph.PlusCircle =>
            "O 12 12 9 M 12 8 V 16 M 8 12 H 16",
        MacIconGlyph.MinusCircle =>
            "O 12 12 9 M 8 12 H 16",
        MacIconGlyph.Ban =>
            "O 12 12 9 M 5.7 5.7 L 18.3 18.3",
        MacIconGlyph.Verified =>
            "M 12 2.5 L 14.5 4.3 L 17.6 4.2 L 18.6 7.2 L 21.2 9 L 20.3 12 L 21.2 15 L 18.6 16.8 L 17.6 19.8 L 14.5 19.7 L 12 21.5 L 9.5 19.7 L 6.4 19.8 L 5.4 16.8 L 2.8 15 L 3.7 12 L 2.8 9 L 5.4 7.2 L 6.4 4.2 L 9.5 4.3 Z M 8.8 12.2 L 11 14.4 L 15.4 9.8",
        MacIconGlyph.Award =>
            "O 12 9 5.5 M 8.8 13.6 L 7.5 21 L 12 18.5 L 16.5 21 L 15.2 13.6",
        MacIconGlyph.BadgeCheck =>
            "M 8.5 4.5 A 3.8 3.8 0 0 1 15.5 4.5 A 3.8 3.8 0 0 1 19.5 8.5 A 3.8 3.8 0 0 1 19.5 15.5 A 3.8 3.8 0 0 1 15.5 19.5 A 3.8 3.8 0 0 1 8.5 19.5 A 3.8 3.8 0 0 1 4.5 15.5 A 3.8 3.8 0 0 1 4.5 8.5 A 3.8 3.8 0 0 1 8.5 4.5 Z M 9 12.2 L 11.2 14.4 L 15.5 9.8",
        MacIconGlyph.Flame =>
            "M 12 2.8 C 12 2.8 18.5 8.2 18.5 14 C 18.5 17.8 15.6 20.8 12 20.8 C 8.4 20.8 5.5 17.8 5.5 14 C 5.5 11.2 7 9.2 8.2 8 C 8.2 9.8 9.2 10.6 9.8 10.6 C 9.4 7.8 10.8 4.8 12 2.8 Z",
        MacIconGlyph.Zap =>
            "M 13 3 L 4.5 13.5 H 12 L 11 21 L 19.5 10.5 H 12 Z",
        MacIconGlyph.ZapOff =>
            "M 3.5 3.5 L 20.5 20.5 M 12.4 7 L 13 3 L 10.5 6.2 M 8 9.2 L 4.5 13.5 H 12 L 11 21 L 15.8 15.1 M 17.8 12.6 L 19.5 10.5 H 14.2",
        MacIconGlyph.Activity =>
            "M 3 12 H 6.5 L 9.5 4.5 L 14.5 19.5 L 17.5 12 H 21",
        MacIconGlyph.Pulse =>
            "O 12 12 9 M 5.5 12 H 8.5 L 10.5 8 L 13.5 16 L 15.5 12 H 18.5",

        // --- Time, Calendar & Weather ---
        MacIconGlyph.Calendar =>
            "R 3.5 4.5 17 16 2 M 8 2.5 V 6.5 M 16 2.5 V 6.5 M 3.5 9.5 H 20.5",
        MacIconGlyph.CalendarDays =>
            "R 3.5 4.5 17 16 2 M 8 2.5 V 6.5 M 16 2.5 V 6.5 M 3.5 9.5 H 20.5 O 8 13.2 0.7 O 12 13.2 0.7 O 16 13.2 0.7 O 8 16.8 0.7 O 12 16.8 0.7 O 16 16.8 0.7",
        MacIconGlyph.CalendarPlus =>
            "R 3.5 4.5 17 16 2 M 8 2.5 V 6.5 M 16 2.5 V 6.5 M 3.5 9.5 H 20.5 M 12 12.2 V 17.8 M 9.2 15 H 14.8",
        MacIconGlyph.CalendarCheck =>
            "R 3.5 4.5 17 16 2 M 8 2.5 V 6.5 M 16 2.5 V 6.5 M 3.5 9.5 H 20.5 M 9 15 L 11.2 17.2 L 15.5 12.8",
        MacIconGlyph.Clock =>
            "O 12 12 9 M 12 7 V 12 L 15.5 14",
        MacIconGlyph.Timer =>
            "O 12 13.5 7.5 M 9.5 3 H 14.5 M 12 3 V 6 M 12 13.5 L 15.5 10",
        MacIconGlyph.Hourglass =>
            "M 6 3 H 18 M 6 21 H 18 M 7.5 3 V 6.5 C 7.5 9.2 12 11 12 12 C 12 11 16.5 9.2 16.5 6.5 V 3 M 7.5 21 V 17.5 C 7.5 14.8 12 13 12 12 C 12 13 16.5 14.8 16.5 17.5 V 21",
        MacIconGlyph.Stopwatch =>
            "O 12 13.5 7.5 M 10 3 H 14 M 12 3 V 6 M 17.8 7.8 L 19.5 6.2 M 12 13.5 V 9.5",
        MacIconGlyph.AlarmClock =>
            "O 12 13 7.5 M 12 9.5 V 13 L 14.5 14.5 M 5.5 4.2 L 3.2 6.8 M 18.5 4.2 L 20.8 6.8 M 6.8 19 L 5 21 M 17.2 19 L 19 21",
        MacIconGlyph.History =>
            "M 4 12 A 8 8 0 1 0 5.8 6.8 M 4.5 3.5 V 7.5 H 8.5 M 12 7.5 V 12 L 15 14",
        MacIconGlyph.Sunrise =>
            "M 3 18 H 21 M 7.5 18 A 4.5 4.5 0 0 1 16.5 18 M 12 3.5 V 9.5 M 9.5 6 L 12 3.5 L 14.5 6 M 5.2 11.2 L 6.8 12.8 M 18.8 11.2 L 17.2 12.8",
        MacIconGlyph.Sunset =>
            "M 3 18 H 21 M 7.5 18 A 4.5 4.5 0 0 1 16.5 18 M 12 3.5 V 9.5 M 9.5 7 L 12 9.5 L 14.5 7 M 5.2 11.2 L 6.8 12.8 M 18.8 11.2 L 17.2 12.8",
        MacIconGlyph.CloudRain =>
            "M 6.5 15 A 4.2 4.2 0 0 1 7.5 6.8 A 5.2 5.2 0 0 1 17.5 8.2 A 3.6 3.6 0 0 1 17.2 15 Z M 8.5 17.5 L 7.5 20.5 M 12.5 17.5 L 11.5 20.5 M 16.5 17.5 L 15.5 20.5",
        MacIconGlyph.CloudSnow =>
            "M 6.5 15 A 4.2 4.2 0 0 1 7.5 6.8 A 5.2 5.2 0 0 1 17.5 8.2 A 3.6 3.6 0 0 1 17.2 15 Z O 7.5 17.8 0.8 O 12 17.8 0.8 O 16.5 17.8 0.8 O 9.8 20.5 0.8 O 14.2 20.5 0.8",
        MacIconGlyph.Wind =>
            "M 3.5 8.5 H 14.5 A 2.2 2.2 0 1 0 12.5 5.2 M 3.5 12.5 H 18 A 2.5 2.5 0 1 1 15.8 16 M 3.5 16.5 H 10.5 A 2 2 0 1 1 8.8 19.5",
        MacIconGlyph.Thermometer =>
            "M 14.5 14.2 V 5.5 A 2.5 2.5 0 0 0 9.5 5.5 V 14.2 A 3.8 3.8 0 1 0 14.5 14.2 Z M 12 17 V 10.5 O 12 17 1.2",
        MacIconGlyph.Droplet =>
            "M 12 3.2 C 12 3.2 5.5 10.5 5.5 14.8 A 6.5 6.5 0 0 0 18.5 14.8 C 18.5 10.5 12 3.2 12 3.2 Z",
        MacIconGlyph.Umbrella =>
            "M 20.5 13 A 8.5 8.5 0 0 0 3.5 13 Z M 12 3.5 V 4.5 M 12 13 V 18.5 A 2 2 0 0 1 8 18.5",

        // --- Data, Charts & Layout ---
        MacIconGlyph.BarChart =>
            "M 4 20 H 20 M 4 4 V 20 M 8.5 16.5 V 12 M 12.5 16.5 V 7.5 M 16.5 16.5 V 10",
        MacIconGlyph.BarChart2 =>
            "R 4 12 4 8.5 1 R 10 4.5 4 16 1 R 16 8.5 4 12 1",
        MacIconGlyph.LineChart =>
            "M 4 4 V 20 H 20 M 7 15.5 L 11 11 L 14.5 13.5 L 19 7.5",
        MacIconGlyph.PieChart =>
            "M 20.5 13 A 8.5 8.5 0 1 1 11 3.5 V 13 Z M 13.5 3.5 A 8.5 8.5 0 0 1 20.5 10.5 H 13.5 Z",
        MacIconGlyph.AreaChart =>
            "M 4 4 V 20 H 20 M 7 17 V 13 L 11.5 8.5 L 15 11.5 L 19 7 V 17 Z",
        MacIconGlyph.TrendingUp =>
            "M 3.5 17 L 9.5 11 L 13.5 15 L 20.5 7 M 15 7 H 20.5 V 12.5",
        MacIconGlyph.TrendingDown =>
            "M 3.5 7 L 9.5 13 L 13.5 9 L 20.5 17 M 15 17 H 20.5 V 11.5",
        MacIconGlyph.Gauge =>
            "M 4.5 17.5 A 8.8 8.8 0 1 1 19.5 17.5 M 12 14 L 16.2 9.5 O 12 14.5 1.4",
        MacIconGlyph.Table =>
            "R 3.5 4 17 16 2 M 3.5 9 H 20.5 M 3.5 14.5 H 20.5 M 9.5 9 V 20 M 15 9 V 20",
        MacIconGlyph.Grid =>
            "R 3.5 3.5 17 17 2 M 9.2 3.5 V 20.5 M 14.8 3.5 V 20.5 M 3.5 9.2 H 20.5 M 3.5 14.8 H 20.5",
        MacIconGlyph.Columns =>
            "R 3.5 4 17 16 2 M 12 4 V 20",
        MacIconGlyph.Rows =>
            "R 3.5 4 17 16 2 M 3.5 12 H 20.5",
        MacIconGlyph.LayoutDashboard =>
            "R 3.5 3.5 7.5 9.5 1.5 R 13 3.5 7.5 5.5 1.5 R 13 11 7.5 9.5 1.5 R 3.5 15 7.5 5.5 1.5",
        MacIconGlyph.LayoutList =>
            "R 3.5 4.5 5.5 5.5 1.2 R 3.5 14 5.5 5.5 1.2 M 12 6 H 20.5 M 12 9 H 17.5 M 12 15.5 H 20.5 M 12 18.5 H 17.5",
        MacIconGlyph.LayoutGrid =>
            "R 3.5 3.5 4.2 4.2 1 R 9.9 3.5 4.2 4.2 1 R 16.3 3.5 4.2 4.2 1 R 3.5 9.9 4.2 4.2 1 R 9.9 9.9 4.2 4.2 1 R 16.3 9.9 4.2 4.2 1 R 3.5 16.3 4.2 4.2 1 R 9.9 16.3 4.2 4.2 1 R 16.3 16.3 4.2 4.2 1",
        MacIconGlyph.SplitHorizontal =>
            "M 12 4 V 20 M 8.5 12 H 3.5 M 6 9.5 L 3.5 12 L 6 14.5 M 15.5 12 H 20.5 M 18 9.5 L 20.5 12 L 18 14.5",
        MacIconGlyph.SplitVertical =>
            "M 4 12 H 20 M 12 8.5 V 3.5 M 9.5 6 L 12 3.5 L 14.5 6 M 12 15.5 V 20.5 M 9.5 18 L 12 20.5 L 14.5 18",
        MacIconGlyph.Kanban =>
            "R 3.5 4 4.4 14 1.2 R 9.8 4 4.4 9.5 1.2 R 16.1 4 4.4 16 1.2",
        MacIconGlyph.Filter =>
            "M 3.5 5 H 20.5 L 14 12.6 V 19 L 10 17 V 12.6 Z",
        MacIconGlyph.FilterX =>
            "M 3.5 5 H 20.5 L 14 12.6 V 19 L 10 17 V 12.6 Z M 16.5 15 L 20.5 19 M 20.5 15 L 16.5 19",
        MacIconGlyph.SortAsc =>
            "M 6.5 19 V 5 M 3.5 8 L 6.5 5 L 9.5 8 M 12 7 H 15 M 12 12 H 17.5 M 12 17 H 20",
        MacIconGlyph.SortDesc =>
            "M 6.5 5 V 19 M 3.5 16 L 6.5 19 L 9.5 16 M 12 7 H 20 M 12 12 H 17.5 M 12 17 H 15",
        MacIconGlyph.SlidersHorizontal =>
            "M 3.5 6 H 8 M 11 6 H 20.5 R 8 4.2 3 3.6 1 M 3.5 12 H 14 M 17 12 H 20.5 R 14 10.2 3 3.6 1 M 3.5 18 H 6.5 M 9.5 18 H 20.5 R 6.5 16.2 3 3.6 1",
        MacIconGlyph.ZoomIn =>
            "O 10.5 10.5 6.5 M 15.3 15.3 L 20.5 20.5 M 10.5 7.8 V 13.2 M 7.8 10.5 H 13.2",
        MacIconGlyph.ZoomOut =>
            "O 10.5 10.5 6.5 M 15.3 15.3 L 20.5 20.5 M 7.8 10.5 H 13.2",
        MacIconGlyph.Crosshair =>
            "O 12 12 7.5 M 12 2.5 V 6.5 M 12 17.5 V 21.5 M 2.5 12 H 6.5 M 17.5 12 H 21.5",
        MacIconGlyph.Target =>
            "O 12 12 9 O 12 12 5.2 O 12 12 1.6",
        MacIconGlyph.Move =>
            "M 12 3.5 V 20.5 M 3.5 12 H 20.5 M 9.2 6.3 L 12 3.5 L 14.8 6.3 M 9.2 17.7 L 12 20.5 L 14.8 17.7 M 6.3 9.2 L 3.5 12 L 6.3 14.8 M 17.7 9.2 L 20.5 12 L 17.7 14.8",
        MacIconGlyph.GripVertical =>
            "O 9 5.5 1 O 15 5.5 1 O 9 12 1 O 15 12 1 O 9 18.5 1 O 15 18.5 1",
        MacIconGlyph.GripHorizontal =>
            "O 5.5 9 1 O 12 9 1 O 18.5 9 1 O 5.5 15 1 O 12 15 1 O 18.5 15 1",
        MacIconGlyph.Pin =>
            "M 14.2 3.8 L 20.2 9.8 L 18.4 11.6 L 16.6 10.6 L 13.2 14 L 14 16.6 L 12.2 18.4 L 5.6 11.8 L 7.4 10 L 10 10.8 L 13.4 7.4 L 12.4 5.6 Z M 8.9 15.1 L 4 20",
        MacIconGlyph.PinOff =>
            "M 3.5 3.5 L 20.5 20.5 M 12.5 5.8 L 14.2 3.8 L 20.2 9.8 L 18.4 11.6 L 16.6 10.6 L 15 12.2 M 13.2 17.4 L 12.2 18.4 L 5.6 11.8 L 7.4 10 L 10 10.8 L 11 9.8 M 8.9 15.1 L 4 20",

        // --- Devices, Commerce & Misc ---
        MacIconGlyph.Monitor =>
            "R 3 4 18 12.5 2 M 8.5 20 H 15.5 M 12 16.5 V 20",
        MacIconGlyph.Laptop =>
            "R 4.5 4.5 15 11 1.8 M 2.5 18.5 H 21.5 M 4.5 15.5 L 2.5 18.5 M 19.5 15.5 L 21.5 18.5",
        MacIconGlyph.Tablet =>
            "R 5 3 14 18 2 O 12 18 0.8",
        MacIconGlyph.Smartphone =>
            "R 6.5 3 11 18 2 M 10.5 18 H 13.5",
        MacIconGlyph.Watch =>
            "R 7 7 10 10 2.5 M 9 7 L 9.8 3.5 H 14.2 L 15 7 M 9 17 L 9.8 20.5 H 14.2 L 15 17 M 17 10.5 H 18.5 M 12 9.8 V 12.2 L 13.8 13.2",
        MacIconGlyph.Tv =>
            "R 3 7.5 18 12.5 2 M 16.5 3.5 L 12 7.5 L 7.5 3.5",
        MacIconGlyph.Keyboard =>
            "R 3 5.5 18 13 2 M 6.5 9.5 H 7.5 M 10 9.5 H 11 M 13.5 9.5 H 14.5 M 17 9.5 H 18 M 6.5 12.5 H 7.5 M 10 12.5 H 11 M 13.5 12.5 H 14.5 M 17 12.5 H 18 M 8 15.5 H 16",
        MacIconGlyph.Mouse =>
            "R 6.5 3.5 11 17 5.5 M 12 7 V 10.5",
        MacIconGlyph.Printer =>
            "M 7 8 V 4 H 17 V 8 M 6 16.5 H 5 A 2 2 0 0 1 3 14.5 V 10 A 2 2 0 0 1 5 8 H 19 A 2 2 0 0 1 21 10 V 14.5 A 2 2 0 0 1 19 16.5 H 18 R 7 13.5 10 6.5 1 M 17 10.5 H 17.5",
        MacIconGlyph.Scanner =>
            "M 4 5 L 19 9.5 R 3.5 12 17 7 1.8 M 7 15.5 H 11 O 17 15.5 0.9",
        MacIconGlyph.Battery =>
            "R 3 7 16 10 2 M 21 10 V 14",
        MacIconGlyph.BatteryCharging =>
            "M 7.5 7 H 5 A 2 2 0 0 0 3 9 V 15 A 2 2 0 0 0 5 17 H 7.5 M 14.5 7 H 17 A 2 2 0 0 1 19 9 V 15 A 2 2 0 0 1 17 17 H 14.5 M 21 10 V 14 M 11.8 6.5 L 8.8 12.2 H 13.2 L 10.2 17.5",
        MacIconGlyph.BatteryLow =>
            "R 3 7 16 10 2 M 21 10 V 14 M 6.8 10 V 14",
        MacIconGlyph.Power =>
            "M 12 3.5 V 11.5 M 17.5 7 A 7.8 7.8 0 1 1 6.5 7",
        MacIconGlyph.CreditCard =>
            "R 3 5.5 18 13 2 M 3 10 H 21 M 7 14.5 H 10.5",
        MacIconGlyph.Wallet =>
            "M 19 7.5 V 6 A 1.5 1.5 0 0 0 17.5 4.5 H 6 A 2.5 2.5 0 0 0 3.5 7 V 17.5 A 2 2 0 0 0 5.5 19.5 H 18.5 A 2 2 0 0 0 20.5 17.5 V 9.5 A 2 2 0 0 0 18.5 7.5 H 5.5 M 16 12 H 20.5 V 15 H 16 A 1.5 1.5 0 0 1 16 12 Z",
        MacIconGlyph.ShoppingCart =>
            "O 9 19.5 1.5 O 18 19.5 1.5 M 3 4.5 H 5.5 L 7.8 14.5 A 1.5 1.5 0 0 0 9.3 15.8 H 17.5 A 1.5 1.5 0 0 0 19 14.5 L 20.5 7.5 H 6.2",
        MacIconGlyph.ShoppingBag =>
            "M 5.5 7.5 L 4 19 A 1.5 1.5 0 0 0 5.5 20.5 H 18.5 A 1.5 1.5 0 0 0 20 19 L 18.5 7.5 Z M 9 7.5 V 6 A 3 3 0 0 1 15 6 V 7.5",
        MacIconGlyph.Tag =>
            "M 11.5 3.5 H 5.5 A 2 2 0 0 0 3.5 5.5 V 11.5 L 11.8 19.8 A 2 2 0 0 0 14.6 19.8 L 19.8 14.6 A 2 2 0 0 0 19.8 11.8 Z O 7.8 7.8 1",
        MacIconGlyph.Tags =>
            "M 9.8 4.5 H 5 A 1.5 1.5 0 0 0 3.5 6 V 10.8 L 10.8 18.1 A 1.8 1.8 0 0 0 13.3 18.1 L 17.3 14.1 A 1.8 1.8 0 0 0 17.3 11.6 Z O 7.2 8.2 0.9 M 13.5 4.5 L 20 11 A 2 2 0 0 1 20 13.8 L 15.8 18",
        MacIconGlyph.Receipt =>
            "M 5.5 3.5 L 7.7 5 L 9.9 3.5 L 12 5 L 14.1 3.5 L 16.3 5 L 18.5 3.5 V 20.5 L 16.3 19 L 14.1 20.5 L 12 19 L 9.9 20.5 L 7.7 19 L 5.5 20.5 Z M 8.5 9.5 H 15.5 M 8.5 13 H 15.5 M 8.5 16 H 12.5",
        MacIconGlyph.Percent =>
            "M 18.5 5.5 L 5.5 18.5 O 7.2 7.2 2.2 O 16.8 16.8 2.2",
        MacIconGlyph.DollarSign =>
            "M 12 3 V 21 M 16.2 7.2 C 16.2 5.4 14.4 4.5 12 4.5 C 9.3 4.5 7.5 5.8 7.5 7.8 C 7.5 10.2 9.8 11 12.2 11.6 C 14.8 12.3 16.8 13.2 16.8 15.8 C 16.8 18.1 14.7 19.5 11.8 19.5 C 9.2 19.5 7.2 18.2 7.2 16.2",
        MacIconGlyph.Briefcase =>
            "R 3.5 7.5 17 12.5 2 M 9 7.5 V 5.5 A 1.5 1.5 0 0 1 10.5 4 H 13.5 A 1.5 1.5 0 0 1 15 5.5 V 7.5 M 3.5 12.5 H 20.5 M 11 12.5 H 13",
        MacIconGlyph.Building =>
            "R 5 3.5 14 17 1.5 M 9.5 20.5 V 16.5 H 14.5 V 20.5 M 8.5 7.5 H 10 M 14 7.5 H 15.5 M 8.5 11 H 10 M 14 11 H 15.5 M 8.5 14 H 10 M 14 14 H 15.5",
        MacIconGlyph.Store =>
            "M 4 10.5 V 19 A 1.5 1.5 0 0 0 5.5 20.5 H 18.5 A 1.5 1.5 0 0 0 20 19 V 10.5 M 3 8.5 L 5 4 H 19 L 21 8.5 A 2.2 2.2 0 0 1 16.5 8.5 A 2.2 2.2 0 0 1 12 8.5 A 2.2 2.2 0 0 1 7.5 8.5 A 2.2 2.2 0 0 1 3 8.5 Z M 9.5 20.5 V 15 H 14.5 V 20.5",
        MacIconGlyph.Truck =>
            "M 5.5 16.5 H 3 V 6.5 A 1 1 0 0 1 4 5.5 H 14 V 16.5 H 9.5 M 14 9.5 H 18 L 21 12.5 V 16.5 H 19.5 M 14 16.5 H 15.5 O 7.5 17.5 2 O 17.5 17.5 2",
        MacIconGlyph.Lightbulb =>
            "M 9 18 H 15 M 10 21 H 14 M 9.2 15 C 9.2 13.5 7 12.2 7 9.5 A 5 5 0 1 1 17 9.5 C 17 12.2 14.8 13.5 14.8 15 Z",
        MacIconGlyph.Book =>
            "M 5 18.5 V 5.5 A 2 2 0 0 1 7 3.5 H 19 V 17 H 7 A 2 2 0 0 0 5 19 A 2 2 0 0 0 7 21 H 19 V 17",
        MacIconGlyph.BookOpen =>
            "M 12 6.5 C 10.5 5 7.5 4.2 4 4.5 V 18.5 C 7.5 18.2 10.5 19 12 20.5 M 12 6.5 C 13.5 5 16.5 4.2 20 4.5 V 18.5 C 16.5 18.2 13.5 19 12 20.5 M 12 6.5 V 20.5",
        MacIconGlyph.GraduationCap =>
            "M 2.5 9.5 L 12 5 L 21.5 9.5 L 12 14 Z M 6.5 11.5 V 16.5 C 6.5 18.2 9 19.5 12 19.5 C 15 19.5 17.5 18.2 17.5 16.5 V 11.5 M 20 10.2 V 16",
        MacIconGlyph.Coffee =>
            "M 4.5 9 H 16.5 V 15.5 A 4.5 4.5 0 0 1 12 20 H 9 A 4.5 4.5 0 0 1 4.5 15.5 Z M 16.5 10 H 18.2 A 2.3 2.3 0 0 1 18.2 14.6 H 16.5 M 8 4.2 V 6.2 M 11 4.2 V 6.2 M 14 4.2 V 6.2",
        MacIconGlyph.Wrench =>
            "M 14.7 6.3 A 1 1 0 0 0 14.7 7.7 L 16.3 9.3 A 1 1 0 0 0 17.7 9.3 L 20.4 6.6 A 5.4 5.4 0 0 1 13.2 13.4 L 7.2 19.4 A 2 2 0 0 1 4.4 16.6 L 10.4 10.6 A 5.4 5.4 0 0 1 17.4 3.6 Z",
        MacIconGlyph.Hammer =>
            "M 14.5 11.5 L 6.5 19.5 A 1.6 1.6 0 0 1 4.2 17.2 L 12.2 9.2 M 13 5.5 L 16.5 9 L 13.5 12 L 10 8.5 Z M 15.8 6.2 L 17.8 4.2 C 19 3 20.5 3.5 21 5 L 18.5 7.5",
        MacIconGlyph.Cog =>
            "O 12 12 3 O 12 12 7 M 12 2.5 V 5 M 12 19 V 21.5 M 2.5 12 H 5 M 19 12 H 21.5 M 5.3 5.3 L 7.1 7.1 M 16.9 16.9 L 18.7 18.7 M 18.7 5.3 L 16.9 7.1 M 7.1 16.9 L 5.3 18.7",
        MacIconGlyph.Rocket =>
            "M 12 15 L 9 12 C 10.5 7 15 4 20 3.5 C 19.5 8.5 16.5 13 12 15 Z M 9 12 L 5 13 L 3.5 16.5 L 7 15.5 M 12 15 L 11 19 L 7.5 20.5 L 8.5 17 M 4.5 19.5 C 4.5 18 5.5 17 7 17 C 7 18.5 6 19.5 4.5 19.5 Z O 15 9 1.4",
        MacIconGlyph.Sparkle =>
            "M 12 2.5 Q 13 11 21.5 12 Q 13 13 12 21.5 Q 11 13 2.5 12 Q 11 11 12 2.5 Z",
        MacIconGlyph.Magnet =>
            "M 5.5 4.5 V 12.5 A 6.5 6.5 0 0 0 18.5 12.5 V 4.5 H 14.5 V 12.5 A 2.5 2.5 0 0 1 9.5 12.5 V 4.5 Z M 5.5 8.5 H 9.5 M 14.5 8.5 H 18.5",
        MacIconGlyph.Puzzle =>
            "M 6.5 7 H 9.5 A 2.1 2.1 0 1 1 13.5 7 H 17 A 1.5 1.5 0 0 1 18.5 8.5 V 11 A 2.1 2.1 0 1 1 18.5 15 V 17.5 A 1.5 1.5 0 0 1 17 19 H 13.5 A 2.1 2.1 0 1 0 9.5 19 H 6.5 A 1.5 1.5 0 0 1 5 17.5 V 8.5 A 1.5 1.5 0 0 1 6.5 7 Z",
        MacIconGlyph.Anchor =>
            "O 12 5.5 2 M 12 7.5 V 20.5 M 8.5 10.5 H 15.5 M 4.5 13 A 7.5 7.5 0 0 0 19.5 13 M 4 14.5 L 4.5 12.5 L 6.5 13.5 M 20 14.5 L 19.5 12.5 L 17.5 13.5",
        MacIconGlyph.Crown =>
            "M 3.5 18 H 20.5 M 4.5 15 L 3.5 7 L 8.5 11 L 12 5.5 L 15.5 11 L 20.5 7 L 19.5 15 Z",
        MacIconGlyph.Gift =>
            "R 3.5 8 17 3.8 1 M 5 11.8 V 19 A 1.5 1.5 0 0 0 6.5 20.5 H 17.5 A 1.5 1.5 0 0 0 19 19 V 11.8 M 12 8 V 20.5 M 12 8 H 8.5 A 2 2 0 1 1 8.5 4 C 10.8 4 12 8 12 8 Z M 12 8 H 15.5 A 2 2 0 1 0 15.5 4 C 13.2 4 12 8 12 8 Z",
        MacIconGlyph.Smile =>
            "O 12 12 9 O 9 10 0.9 O 15 10 0.9 M 8.2 14.5 C 9.2 16.5 14.8 16.5 15.8 14.5",
        MacIconGlyph.Frown =>
            "O 12 12 9 O 9 10 0.9 O 15 10 0.9 M 8.2 16.2 C 9.2 14.2 14.8 14.2 15.8 16.2",
        MacIconGlyph.Meh =>
            "O 12 12 9 O 9 10 0.9 O 15 10 0.9 M 8.5 15.2 H 15.5",

        _ => null
    };
}
