using System.Collections.ObjectModel;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Logical functional categories for grouping and browsing built-in <see cref="MacIconGlyph"/> icons.
/// </summary>
public enum MacIconCategory
{
    General = 0,
    Navigation = 1,
    Files = 2,
    Editing = 3,
    Media = 4,
    Communication = 5,
    Developer = 6,
    Security = 7,
    TimeAndWeather = 8,
    DataAndLayout = 9,
    DevicesAndCommerce = 10
}

/// <summary>
/// Immutable discovery metadata describing a single built-in <see cref="MacIconGlyph"/>.
/// </summary>
public sealed class MacIconMetadata
{
    public MacIconMetadata(
        MacIconGlyph glyph,
        string name,
        MacIconCategory category,
        IReadOnlyList<string> keywords,
        bool isFilled = false)
    {
        Glyph = glyph;
        Name = name ?? string.Empty;
        Category = category;
        Keywords = keywords ?? Array.Empty<string>();
        IsFilled = isFilled;
    }

    /// <summary>Gets the icon glyph identifier.</summary>
    public MacIconGlyph Glyph { get; }

    /// <summary>Gets the canonical enum name of the glyph.</summary>
    public string Name { get; }

    /// <summary>Gets the primary category this icon belongs to.</summary>
    public MacIconCategory Category { get; }

    /// <summary>Gets descriptive search tags and synonyms for discovery.</summary>
    public IReadOnlyList<string> Keywords { get; }

    /// <summary>Gets whether this glyph is a solid filled variant.</summary>
    public bool IsFilled { get; }
}

/// <summary>
/// AOT-safe, reflection-free catalog providing metadata, category browsing, keyword search,
/// and name parsing for every built-in <see cref="MacIconGlyph"/>.
/// </summary>
public static class MacIconCatalog
{
    private const int CategoryCount = (int)MacIconCategory.DevicesAndCommerce + 1;
    private const int GlyphSlots = (int)MacIconGlyph.Meh + 1;

    private static readonly char[] SearchSeparators = { ' ', '\t', '\r', '\n' };
    private static readonly ReadOnlyCollection<MacIconMetadata> AllItems;
    private static readonly ReadOnlyCollection<MacIconMetadata>[] ByCategory;
    private static readonly MacIconMetadata?[] ByGlyph;
    private static readonly Dictionary<string, MacIconGlyph> NameLookup;

    static MacIconCatalog()
    {
        MacIconMetadata[] entries = BuildCatalogEntries();
        AllItems = new ReadOnlyCollection<MacIconMetadata>(entries);

        var categoryBuckets = new List<MacIconMetadata>[CategoryCount];
        for (int c = 0; c < CategoryCount; c++)
            categoryBuckets[c] = new List<MacIconMetadata>(32);

        ByGlyph = new MacIconMetadata?[GlyphSlots];
        NameLookup = new Dictionary<string, MacIconGlyph>(entries.Length + 1, StringComparer.OrdinalIgnoreCase);
        NameLookup["None"] = MacIconGlyph.None;

        for (int i = 0; i < entries.Length; i++)
        {
            MacIconMetadata item = entries[i];
            int catIdx = (int)item.Category;
            if ((uint)catIdx < (uint)CategoryCount)
                categoryBuckets[catIdx].Add(item);

            int glyphIdx = (int)item.Glyph;
            if ((uint)glyphIdx < (uint)GlyphSlots)
                ByGlyph[glyphIdx] = item;

            NameLookup[item.Name] = item.Glyph;
        }

        ByCategory = new ReadOnlyCollection<MacIconMetadata>[CategoryCount];
        for (int c = 0; c < CategoryCount; c++)
            ByCategory[c] = new ReadOnlyCollection<MacIconMetadata>(categoryBuckets[c].ToArray());
    }

    /// <summary>
    /// Gets metadata for every non-<see cref="MacIconGlyph.None"/> built-in icon.
    /// </summary>
    public static IReadOnlyList<MacIconMetadata> All => AllItems;

    /// <summary>
    /// Returns all built-in icons belonging to <paramref name="category"/>.
    /// </summary>
    public static IReadOnlyList<MacIconMetadata> GetByCategory(MacIconCategory category)
    {
        int index = (int)category;
        if ((uint)index >= (uint)ByCategory.Length)
            return Array.Empty<MacIconMetadata>();

        return ByCategory[index];
    }

    /// <summary>
    /// Returns metadata for <paramref name="glyph"/>, or <see langword="null"/> for <see cref="MacIconGlyph.None"/>
    /// or unrecognized values.
    /// </summary>
    public static MacIconMetadata? GetMetadata(MacIconGlyph glyph)
    {
        int index = (int)glyph;
        if ((uint)index >= (uint)ByGlyph.Length)
            return null;

        return ByGlyph[index];
    }

    /// <summary>
    /// Searches icons by case-insensitive substring matching against icon names and keywords,
    /// optionally scoped to <paramref name="category"/>.
    /// </summary>
    public static IReadOnlyList<MacIconMetadata> Search(string? query, MacIconCategory? category = null)
    {
        IReadOnlyList<MacIconMetadata> source = category.HasValue
            ? GetByCategory(category.Value)
            : AllItems;

        if (string.IsNullOrWhiteSpace(query))
            return source;

        string trimmed = query!.Trim();
        string[] tokens = trimmed.Split(SearchSeparators, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
            return source;

        var matches = new List<MacIconMetadata>(32);
        for (int i = 0; i < source.Count; i++)
        {
            MacIconMetadata item = source[i];
            if (MatchesAllTokens(item, tokens))
                matches.Add(item);
        }

        return matches;
    }

    /// <summary>
    /// Parses a glyph name into a <see cref="MacIconGlyph"/> using an AOT-safe dictionary lookup
    /// without <see cref="Enum"/> reflection overhead.
    /// </summary>
    public static bool TryParse(string? name, out MacIconGlyph glyph)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            glyph = MacIconGlyph.None;
            return false;
        }

        string key = name!.Trim();
        if (NameLookup.TryGetValue(key, out MacIconGlyph found))
        {
            glyph = found;
            return true;
        }

        glyph = MacIconGlyph.None;
        return false;
    }

    private static bool MatchesAllTokens(MacIconMetadata item, string[] tokens)
    {
        for (int t = 0; t < tokens.Length; t++)
        {
            string token = tokens[t];
            if (item.Name.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                continue;

            bool keywordMatched = false;
            IReadOnlyList<string> keywords = item.Keywords;
            for (int k = 0; k < keywords.Count; k++)
            {
                if (keywords[k].IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    keywordMatched = true;
                    break;
                }
            }

            if (!keywordMatched)
                return false;
        }

        return true;
    }

    private static MacIconMetadata Icon(
        MacIconGlyph glyph,
        string name,
        MacIconCategory category,
        bool isFilled,
        params string[] keywords) =>
        new(glyph, name, category, keywords, isFilled);

    private static MacIconMetadata Icon(
        MacIconGlyph glyph,
        string name,
        MacIconCategory category,
        params string[] keywords) =>
        new(glyph, name, category, keywords, isFilled: false);

    private static MacIconMetadata[] BuildCatalogEntries() => new[]
    {
        // --- General (Core UI primitives & actions) ---
        Icon(MacIconGlyph.Overview, "Overview", MacIconCategory.General, "dashboard", "grid", "apps", "tiles", "summary"),
        Icon(MacIconGlyph.Sparkles, "Sparkles", MacIconCategory.General, "ai", "magic", "stars", "shine", "intelligence"),
        Icon(MacIconGlyph.Layers, "Layers", MacIconCategory.General, "stack", "depth", "pages", "overlay", "hierarchy"),
        Icon(MacIconGlyph.Search, "Search", MacIconCategory.General, "find", "magnifier", "lookup", "spotlight", "query"),
        Icon(MacIconGlyph.Settings, "Settings", MacIconCategory.General, "gear", "preferences", "config", "options", "system"),
        Icon(MacIconGlyph.Check, "Check", MacIconCategory.General, "done", "confirm", "tick", "ok", "success"),
        Icon(MacIconGlyph.Close, "Close", MacIconCategory.General, "cancel", "dismiss", "exit", "x", "cross"),
        Icon(MacIconGlyph.Plus, "Plus", MacIconCategory.General, "add", "new", "create", "insert", "increase"),
        Icon(MacIconGlyph.Minus, "Minus", MacIconCategory.General, "subtract", "remove", "decrease", "dash", "collapse"),
        Icon(MacIconGlyph.Info, "Info", MacIconCategory.General, "information", "details", "about", "help", "notice"),
        Icon(MacIconGlyph.Warning, "Warning", MacIconCategory.General, "alert", "caution", "danger", "triangle", "exclamation"),
        Icon(MacIconGlyph.Palette, "Palette", MacIconCategory.General, "color", "theme", "appearance", "paint", "design"),

        // --- Navigation & Arrows ---
        Icon(MacIconGlyph.ChevronRight, "ChevronRight", MacIconCategory.Navigation, "next", "forward", "disclosure", "arrow", "right"),
        Icon(MacIconGlyph.ChevronLeft, "ChevronLeft", MacIconCategory.Navigation, "back", "previous", "arrow", "left"),
        Icon(MacIconGlyph.ChevronUp, "ChevronUp", MacIconCategory.Navigation, "collapse", "up", "caret", "arrow"),
        Icon(MacIconGlyph.ChevronDown, "ChevronDown", MacIconCategory.Navigation, "expand", "dropdown", "down", "caret", "arrow"),
        Icon(MacIconGlyph.ChevronsLeft, "ChevronsLeft", MacIconCategory.Navigation, "first", "rewind", "double", "back", "left"),
        Icon(MacIconGlyph.ChevronsRight, "ChevronsRight", MacIconCategory.Navigation, "last", "fast", "double", "next", "right"),
        Icon(MacIconGlyph.ChevronsUpDown, "ChevronsUpDown", MacIconCategory.Navigation, "select", "picker", "combobox", "reorder", "sort"),
        Icon(MacIconGlyph.ArrowLeft, "ArrowLeft", MacIconCategory.Navigation, "back", "previous", "direction", "west"),
        Icon(MacIconGlyph.ArrowRight, "ArrowRight", MacIconCategory.Navigation, "forward", "next", "continue", "east"),
        Icon(MacIconGlyph.ArrowUp, "ArrowUp", MacIconCategory.Navigation, "north", "top", "scroll", "ascend"),
        Icon(MacIconGlyph.ArrowDown, "ArrowDown", MacIconCategory.Navigation, "south", "bottom", "descend"),
        Icon(MacIconGlyph.ArrowUpRight, "ArrowUpRight", MacIconCategory.Navigation, "external", "open", "diagonal", "outbound"),
        Icon(MacIconGlyph.ArrowDownLeft, "ArrowDownLeft", MacIconCategory.Navigation, "inbound", "return", "diagonal"),
        Icon(MacIconGlyph.ArrowUpDown, "ArrowUpDown", MacIconCategory.Navigation, "swap", "vertical", "sort", "exchange"),
        Icon(MacIconGlyph.ArrowLeftRight, "ArrowLeftRight", MacIconCategory.Navigation, "swap", "horizontal", "exchange", "transfer"),
        Icon(MacIconGlyph.CornerDownLeft, "CornerDownLeft", MacIconCategory.Navigation, "enter", "return", "reply", "newline"),
        Icon(MacIconGlyph.CornerUpRight, "CornerUpRight", MacIconCategory.Navigation, "forward", "redirect", "share", "turn"),
        Icon(MacIconGlyph.Home, "Home", MacIconCategory.Navigation, "house", "start", "main", "root", "landing"),
        Icon(MacIconGlyph.Compass, "Compass", MacIconCategory.Navigation, "safari", "explore", "discover", "direction", "browser"),
        Icon(MacIconGlyph.Map, "Map", MacIconCategory.Navigation, "location", "geography", "atlas", "route", "travel"),
        Icon(MacIconGlyph.MapPin, "MapPin", MacIconCategory.Navigation, "location", "marker", "place", "gps", "address"),
        Icon(MacIconGlyph.Navigation, "Navigation", MacIconCategory.Navigation, "gps", "cursor", "pointer", "location", "arrow"),
        Icon(MacIconGlyph.Menu, "Menu", MacIconCategory.Navigation, "hamburger", "bars", "navigation", "drawer", "lines"),
        Icon(MacIconGlyph.MoreHorizontal, "MoreHorizontal", MacIconCategory.Navigation, "ellipsis", "dots", "actions", "overflow", "options"),
        Icon(MacIconGlyph.MoreVertical, "MoreVertical", MacIconCategory.Navigation, "ellipsis", "kebab", "dots", "actions", "overflow"),
        Icon(MacIconGlyph.ExternalLink, "ExternalLink", MacIconCategory.Navigation, "open", "browser", "outbound", "launch", "url"),
        Icon(MacIconGlyph.LogIn, "LogIn", MacIconCategory.Navigation, "signin", "enter", "authenticate", "account", "session"),
        Icon(MacIconGlyph.LogOut, "LogOut", MacIconCategory.Navigation, "signout", "exit", "leave", "disconnect", "session"),
        Icon(MacIconGlyph.SidebarLeft, "SidebarLeft", MacIconCategory.Navigation, "panel", "drawer", "layout", "navigator", "toggle"),
        Icon(MacIconGlyph.SidebarRight, "SidebarRight", MacIconCategory.Navigation, "inspector", "panel", "drawer", "layout", "toggle"),
        Icon(MacIconGlyph.PanelTop, "PanelTop", MacIconCategory.Navigation, "header", "toolbar", "window", "top", "layout"),
        Icon(MacIconGlyph.PanelBottom, "PanelBottom", MacIconCategory.Navigation, "footer", "console", "terminal", "bottom", "layout"),
        Icon(MacIconGlyph.Maximize, "Maximize", MacIconCategory.Navigation, "fullscreen", "enlarge", "window", "corners"),
        Icon(MacIconGlyph.Minimize, "Minimize", MacIconCategory.Navigation, "exit", "restore", "compact", "window", "corners"),
        Icon(MacIconGlyph.Expand, "Expand", MacIconCategory.Navigation, "scale", "stretch", "fullscreen", "grow", "arrows"),
        Icon(MacIconGlyph.Shrink, "Shrink", MacIconCategory.Navigation, "collapse", "compress", "reduce", "contract", "arrows"),

        // --- Files & Folders ---
        Icon(MacIconGlyph.Folder, "Folder", MacIconCategory.Files, "directory", "finder", "collection", "group"),
        Icon(MacIconGlyph.File, "File", MacIconCategory.Files, "document", "page", "paper", "blank"),
        Icon(MacIconGlyph.FileText, "FileText", MacIconCategory.Files, "document", "notes", "txt", "readme", "article"),
        Icon(MacIconGlyph.FileCode, "FileCode", MacIconCategory.Files, "source", "script", "program", "csharp", "code"),
        Icon(MacIconGlyph.FileImage, "FileImage", MacIconCategory.Files, "photo", "picture", "png", "jpg", "media"),
        Icon(MacIconGlyph.FileVideo, "FileVideo", MacIconCategory.Files, "movie", "clip", "mp4", "media", "film"),
        Icon(MacIconGlyph.FileAudio, "FileAudio", MacIconCategory.Files, "music", "sound", "mp3", "wav", "track"),
        Icon(MacIconGlyph.FileArchive, "FileArchive", MacIconCategory.Files, "zip", "compressed", "tar", "bundle", "package"),
        Icon(MacIconGlyph.FilePdf, "FilePdf", MacIconCategory.Files, "pdf", "document", "report", "acrobat", "export"),
        Icon(MacIconGlyph.FileSpreadsheet, "FileSpreadsheet", MacIconCategory.Files, "excel", "csv", "numbers", "table", "sheet"),
        Icon(MacIconGlyph.FilePlus, "FilePlus", MacIconCategory.Files, "new", "create", "add", "document"),
        Icon(MacIconGlyph.FileCheck, "FileCheck", MacIconCategory.Files, "approved", "verified", "valid", "complete", "document"),
        Icon(MacIconGlyph.FileX, "FileX", MacIconCategory.Files, "delete", "remove", "missing", "error", "corrupt"),
        Icon(MacIconGlyph.FileSearch, "FileSearch", MacIconCategory.Files, "find", "inspect", "preview", "lookup", "document"),
        Icon(MacIconGlyph.FolderOpen, "FolderOpen", MacIconCategory.Files, "directory", "browse", "active", "expanded"),
        Icon(MacIconGlyph.FolderPlus, "FolderPlus", MacIconCategory.Files, "new", "create", "add", "directory"),
        Icon(MacIconGlyph.FolderMinus, "FolderMinus", MacIconCategory.Files, "remove", "delete", "directory"),
        Icon(MacIconGlyph.FolderCheck, "FolderCheck", MacIconCategory.Files, "synced", "complete", "verified", "directory"),
        Icon(MacIconGlyph.FolderSearch, "FolderSearch", MacIconCategory.Files, "find", "browse", "locate", "directory"),
        Icon(MacIconGlyph.FolderTree, "FolderTree", MacIconCategory.Files, "hierarchy", "structure", "explorer", "nested", "directories"),
        Icon(MacIconGlyph.Archive, "Archive", MacIconCategory.Files, "box", "storage", "backup", "old", "vault"),
        Icon(MacIconGlyph.Inbox, "Inbox", MacIconCategory.Files, "tray", "mail", "incoming", "messages", "queue"),
        Icon(MacIconGlyph.HardDrive, "HardDrive", MacIconCategory.Files, "disk", "ssd", "storage", "volume", "drive"),
        Icon(MacIconGlyph.Save, "Save", MacIconCategory.Files, "floppy", "disk", "store", "persist", "write"),
        Icon(MacIconGlyph.SaveAll, "SaveAll", MacIconCategory.Files, "save", "batch", "multiple", "disk", "persist"),
        Icon(MacIconGlyph.Download, "Download", MacIconCategory.Files, "save", "fetch", "get", "install", "arrow"),
        Icon(MacIconGlyph.Upload, "Upload", MacIconCategory.Files, "publish", "push", "send", "transfer", "arrow"),
        Icon(MacIconGlyph.Import, "Import", MacIconCategory.Files, "load", "open", "ingest", "file", "in"),
        Icon(MacIconGlyph.Export, "Export", MacIconCategory.Files, "output", "extract", "save", "file", "out"),
        Icon(MacIconGlyph.Paperclip, "Paperclip", MacIconCategory.Files, "attach", "attachment", "file", "clip"),
        Icon(MacIconGlyph.Clipboard, "Clipboard", MacIconCategory.Files, "board", "notes", "paste", "buffer"),
        Icon(MacIconGlyph.ClipboardCopy, "ClipboardCopy", MacIconCategory.Files, "copy", "duplicate", "yank", "buffer"),
        Icon(MacIconGlyph.ClipboardCheck, "ClipboardCheck", MacIconCategory.Files, "copied", "done", "verified", "task"),

        // --- Editing & Formatting ---
        Icon(MacIconGlyph.Edit, "Edit", MacIconCategory.Editing, "compose", "write", "modify", "rename", "pencil"),
        Icon(MacIconGlyph.Pencil, "Pencil", MacIconCategory.Editing, "draw", "write", "sketch", "edit", "annotate"),
        Icon(MacIconGlyph.PenTool, "PenTool", MacIconCategory.Editing, "vector", "bezier", "path", "design", "nib"),
        Icon(MacIconGlyph.Eraser, "Eraser", MacIconCategory.Editing, "clear", "wipe", "rub", "remove", "clean"),
        Icon(MacIconGlyph.Copy, "Copy", MacIconCategory.Editing, "duplicate", "clone", "clipboard", "pages"),
        Icon(MacIconGlyph.Cut, "Cut", MacIconCategory.Editing, "scissors", "snip", "trim", "clipboard"),
        Icon(MacIconGlyph.Paste, "Paste", MacIconCategory.Editing, "clipboard", "insert", "apply", "document"),
        Icon(MacIconGlyph.Trash, "Trash", MacIconCategory.Editing, "delete", "remove", "bin", "garbage", "discard"),
        Icon(MacIconGlyph.Undo, "Undo", MacIconCategory.Editing, "revert", "back", "ctrlz", "history", "step"),
        Icon(MacIconGlyph.Redo, "Redo", MacIconCategory.Editing, "repeat", "forward", "ctrly", "history", "step"),
        Icon(MacIconGlyph.RotateCw, "RotateCw", MacIconCategory.Editing, "turn", "clockwise", "spin", "right", "orient"),
        Icon(MacIconGlyph.RotateCcw, "RotateCcw", MacIconCategory.Editing, "turn", "counterclockwise", "spin", "left", "reset"),
        Icon(MacIconGlyph.Refresh, "Refresh", MacIconCategory.Editing, "reload", "update", "renew", "retry", "arrows"),
        Icon(MacIconGlyph.Sync, "Sync", MacIconCategory.Editing, "synchronize", "cloud", "mirror", "update", "orbit"),
        Icon(MacIconGlyph.Bold, "Bold", MacIconCategory.Editing, "strong", "weight", "font", "typography", "text"),
        Icon(MacIconGlyph.Italic, "Italic", MacIconCategory.Editing, "emphasis", "oblique", "slant", "font", "text"),
        Icon(MacIconGlyph.Underline, "Underline", MacIconCategory.Editing, "underscore", "format", "font", "text"),
        Icon(MacIconGlyph.Strikethrough, "Strikethrough", MacIconCategory.Editing, "strike", "crossout", "del", "format", "text"),
        Icon(MacIconGlyph.AlignLeft, "AlignLeft", MacIconCategory.Editing, "paragraph", "justify", "format", "text"),
        Icon(MacIconGlyph.AlignCenter, "AlignCenter", MacIconCategory.Editing, "paragraph", "middle", "format", "text"),
        Icon(MacIconGlyph.AlignRight, "AlignRight", MacIconCategory.Editing, "paragraph", "flush", "format", "text"),
        Icon(MacIconGlyph.AlignJustify, "AlignJustify", MacIconCategory.Editing, "paragraph", "block", "full", "text"),
        Icon(MacIconGlyph.List, "List", MacIconCategory.Editing, "bullets", "items", "unordered", "menu"),
        Icon(MacIconGlyph.ListOrdered, "ListOrdered", MacIconCategory.Editing, "numbered", "steps", "sequence", "outline"),
        Icon(MacIconGlyph.ListChecks, "ListChecks", MacIconCategory.Editing, "todo", "checklist", "tasks", "done"),
        Icon(MacIconGlyph.Indent, "Indent", MacIconCategory.Editing, "tab", "increase", "nest", "paragraph"),
        Icon(MacIconGlyph.Outdent, "Outdent", MacIconCategory.Editing, "dedent", "decrease", "unnest", "paragraph"),
        Icon(MacIconGlyph.Quote, "Quote", MacIconCategory.Editing, "blockquote", "citation", "excerpt", "speech"),
        Icon(MacIconGlyph.Heading, "Heading", MacIconCategory.Editing, "title", "header", "h1", "typography"),
        Icon(MacIconGlyph.Type, "Type", MacIconCategory.Editing, "font", "typography", "text", "letter"),
        Icon(MacIconGlyph.Hash, "Hash", MacIconCategory.Editing, "hashtag", "number", "pound", "channel", "tag"),
        Icon(MacIconGlyph.Link, "Link", MacIconCategory.Editing, "url", "chain", "hyperlink", "connect", "anchor"),
        Icon(MacIconGlyph.Unlink, "Unlink", MacIconCategory.Editing, "break", "detach", "disconnect", "chain"),
        Icon(MacIconGlyph.Crop, "Crop", MacIconCategory.Editing, "trim", "frame", "resize", "photo", "cut"),
        Icon(MacIconGlyph.Scissors, "Scissors", MacIconCategory.Editing, "cut", "trim", "snip", "craft"),
        Icon(MacIconGlyph.Wand, "Wand", MacIconCategory.Editing, "magic", "auto", "enhance", "select", "wizard"),
        Icon(MacIconGlyph.Brush, "Brush", MacIconCategory.Editing, "paint", "draw", "style", "art", "stroke"),
        Icon(MacIconGlyph.Pipette, "Pipette", MacIconCategory.Editing, "eyedropper", "color", "picker", "sample"),
        Icon(MacIconGlyph.Highlighter, "Highlighter", MacIconCategory.Editing, "marker", "emphasize", "annotate", "pen"),

        // --- Media & Controls ---
        Icon(MacIconGlyph.Play, "Play", MacIconCategory.Media, "start", "resume", "run", "video", "audio"),
        Icon(MacIconGlyph.Pause, "Pause", MacIconCategory.Media, "hold", "wait", "suspend", "playback"),
        Icon(MacIconGlyph.Stop, "Stop", MacIconCategory.Media, "halt", "end", "square", "playback"),
        Icon(MacIconGlyph.SkipBack, "SkipBack", MacIconCategory.Media, "previous", "track", "start", "playback"),
        Icon(MacIconGlyph.SkipForward, "SkipForward", MacIconCategory.Media, "next", "track", "jump", "playback"),
        Icon(MacIconGlyph.Rewind, "Rewind", MacIconCategory.Media, "backward", "seek", "reverse", "playback"),
        Icon(MacIconGlyph.FastForward, "FastForward", MacIconCategory.Media, "forward", "seek", "speed", "playback"),
        Icon(MacIconGlyph.Volume, "Volume", MacIconCategory.Media, "sound", "audio", "speaker", "low"),
        Icon(MacIconGlyph.Volume1, "Volume1", MacIconCategory.Media, "sound", "audio", "medium", "speaker"),
        Icon(MacIconGlyph.Volume2, "Volume2", MacIconCategory.Media, "sound", "audio", "loud", "high", "speaker"),
        Icon(MacIconGlyph.VolumeMute, "VolumeMute", MacIconCategory.Media, "silent", "mute", "quiet", "off", "audio"),
        Icon(MacIconGlyph.Mic, "Mic", MacIconCategory.Media, "microphone", "record", "voice", "audio", "input"),
        Icon(MacIconGlyph.MicOff, "MicOff", MacIconCategory.Media, "mute", "microphone", "silent", "disabled"),
        Icon(MacIconGlyph.Headphones, "Headphones", MacIconCategory.Media, "audio", "listen", "music", "headset", "airpods"),
        Icon(MacIconGlyph.Speaker, "Speaker", MacIconCategory.Media, "audio", "homepod", "sound", "output", "woofer"),
        Icon(MacIconGlyph.Music, "Music", MacIconCategory.Media, "song", "note", "melody", "audio", "playlist"),
        Icon(MacIconGlyph.Video, "Video", MacIconCategory.Media, "facetime", "camera", "record", "meeting", "movie"),
        Icon(MacIconGlyph.VideoOff, "VideoOff", MacIconCategory.Media, "camera", "disabled", "mute", "meeting"),
        Icon(MacIconGlyph.Camera, "Camera", MacIconCategory.Media, "photo", "capture", "snapshot", "lens", "picture"),
        Icon(MacIconGlyph.CameraOff, "CameraOff", MacIconCategory.Media, "photo", "disabled", "blocked", "privacy"),
        Icon(MacIconGlyph.Image, "Image", MacIconCategory.Media, "photo", "picture", "gallery", "artwork", "wallpaper"),
        Icon(MacIconGlyph.Film, "Film", MacIconCategory.Media, "cinema", "movie", "strip", "video", "frames"),
        Icon(MacIconGlyph.Cast, "Cast", MacIconCategory.Media, "chromecast", "stream", "screen", "mirror", "tv"),
        Icon(MacIconGlyph.AirPlay, "AirPlay", MacIconCategory.Media, "apple", "stream", "mirror", "screen", "cast"),
        Icon(MacIconGlyph.Repeat, "Repeat", MacIconCategory.Media, "loop", "cycle", "replay", "playback"),
        Icon(MacIconGlyph.Shuffle, "Shuffle", MacIconCategory.Media, "random", "mix", "order", "playback"),
        Icon(MacIconGlyph.Radio, "Radio", MacIconCategory.Media, "broadcast", "live", "signal", "podcast", "waves"),
        Icon(MacIconGlyph.Disc, "Disc", MacIconCategory.Media, "cd", "dvd", "album", "vinyl", "optical"),

        // --- Communication & People ---
        Icon(MacIconGlyph.Bell, "Bell", MacIconCategory.Communication, "notification", "alert", "reminder", "alarm"),
        Icon(MacIconGlyph.Mail, "Mail", MacIconCategory.Communication, "email", "envelope", "message", "letter"),
        Icon(MacIconGlyph.MailOpen, "MailOpen", MacIconCategory.Communication, "email", "read", "envelope", "opened"),
        Icon(MacIconGlyph.Send, "Send", MacIconCategory.Communication, "submit", "paperplane", "deliver", "post", "message"),
        Icon(MacIconGlyph.MessageCircle, "MessageCircle", MacIconCategory.Communication, "chat", "imessage", "bubble", "comment", "talk"),
        Icon(MacIconGlyph.MessageSquare, "MessageSquare", MacIconCategory.Communication, "chat", "comment", "feedback", "dialog", "reply"),
        Icon(MacIconGlyph.Phone, "Phone", MacIconCategory.Communication, "call", "telephone", "voice", "contact"),
        Icon(MacIconGlyph.PhoneCall, "PhoneCall", MacIconCategory.Communication, "ringing", "dial", "active", "voice", "telephone"),
        Icon(MacIconGlyph.PhoneOff, "PhoneOff", MacIconCategory.Communication, "hangup", "end", "missed", "silent", "telephone"),
        Icon(MacIconGlyph.User, "User", MacIconCategory.Communication, "person", "profile", "account", "avatar", "member"),
        Icon(MacIconGlyph.UserPlus, "UserPlus", MacIconCategory.Communication, "invite", "add", "follow", "register", "member"),
        Icon(MacIconGlyph.UserMinus, "UserMinus", MacIconCategory.Communication, "remove", "unfollow", "kick", "member"),
        Icon(MacIconGlyph.UserCheck, "UserCheck", MacIconCategory.Communication, "verified", "approved", "following", "member"),
        Icon(MacIconGlyph.Users, "Users", MacIconCategory.Communication, "team", "group", "people", "community", "members"),
        Icon(MacIconGlyph.Contact, "Contact", MacIconCategory.Communication, "addressbook", "card", "directory", "person", "vcard"),
        Icon(MacIconGlyph.AtSign, "AtSign", MacIconCategory.Communication, "mention", "email", "handle", "username"),
        Icon(MacIconGlyph.Share, "Share", MacIconCategory.Communication, "airdrop", "publish", "send", "export", "social"),
        Icon(MacIconGlyph.Share2, "Share2", MacIconCategory.Communication, "network", "nodes", "social", "distribute"),
        Icon(MacIconGlyph.ThumbsUp, "ThumbsUp", MacIconCategory.Communication, "like", "approve", "upvote", "agree", "good"),
        Icon(MacIconGlyph.ThumbsDown, "ThumbsDown", MacIconCategory.Communication, "dislike", "reject", "downvote", "disagree"),
        Icon(MacIconGlyph.Heart, "Heart", MacIconCategory.Communication, "love", "like", "favorite", "health", "outline"),
        Icon(MacIconGlyph.HeartFilled, "HeartFilled", MacIconCategory.Communication, true, "love", "like", "favorite", "solid", "filled"),
        Icon(MacIconGlyph.Star, "Star", MacIconCategory.Communication, "favorite", "rating", "bookmark", "featured", "outline"),
        Icon(MacIconGlyph.StarFilled, "StarFilled", MacIconCategory.Communication, true, "favorite", "rating", "featured", "solid", "filled"),
        Icon(MacIconGlyph.Bookmark, "Bookmark", MacIconCategory.Communication, "save", "reading", "ribbon", "later", "outline"),
        Icon(MacIconGlyph.BookmarkFilled, "BookmarkFilled", MacIconCategory.Communication, true, "saved", "reading", "ribbon", "solid", "filled"),
        Icon(MacIconGlyph.Flag, "Flag", MacIconCategory.Communication, "report", "mark", "milestone", "priority", "pinned"),
        Icon(MacIconGlyph.BellOff, "BellOff", MacIconCategory.Communication, "mute", "dnd", "silent", "notifications", "quiet"),
        Icon(MacIconGlyph.BellRing, "BellRing", MacIconCategory.Communication, "alert", "active", "ringing", "notification"),
        Icon(MacIconGlyph.Megaphone, "Megaphone", MacIconCategory.Communication, "announce", "broadcast", "news", "release", "marketing"),
        Icon(MacIconGlyph.Rss, "Rss", MacIconCategory.Communication, "feed", "subscribe", "blog", "podcast", "syndicate"),

        // --- Developer & Technical ---
        Icon(MacIconGlyph.Code, "Code", MacIconCategory.Developer, "programming", "html", "tags", "brackets", "dev"),
        Icon(MacIconGlyph.Code2, "Code2", MacIconCategory.Developer, "programming", "source", "slash", "developer", "markup"),
        Icon(MacIconGlyph.Terminal, "Terminal", MacIconCategory.Developer, "console", "cli", "shell", "prompt", "bash"),
        Icon(MacIconGlyph.Command, "Command", MacIconCategory.Developer, "cmd", "shortcut", "apple", "macos", "hotkey"),
        Icon(MacIconGlyph.Braces, "Braces", MacIconCategory.Developer, "json", "curly", "object", "block", "code"),
        Icon(MacIconGlyph.Brackets, "Brackets", MacIconCategory.Developer, "array", "square", "index", "code"),
        Icon(MacIconGlyph.Bug, "Bug", MacIconCategory.Developer, "debug", "issue", "defect", "error", "inspect"),
        Icon(MacIconGlyph.GitBranch, "GitBranch", MacIconCategory.Developer, "vcs", "fork", "source", "branch", "git"),
        Icon(MacIconGlyph.GitCommit, "GitCommit", MacIconCategory.Developer, "vcs", "revision", "snapshot", "node", "git"),
        Icon(MacIconGlyph.GitMerge, "GitMerge", MacIconCategory.Developer, "vcs", "combine", "integrate", "branch", "git"),
        Icon(MacIconGlyph.GitPullRequest, "GitPullRequest", MacIconCategory.Developer, "pr", "review", "vcs", "merge", "git"),
        Icon(MacIconGlyph.GitCompare, "GitCompare", MacIconCategory.Developer, "diff", "changes", "vcs", "compare", "git"),
        Icon(MacIconGlyph.Database, "Database", MacIconCategory.Developer, "sql", "storage", "data", "table", "cylinder"),
        Icon(MacIconGlyph.Server, "Server", MacIconCategory.Developer, "host", "backend", "rack", "machine", "cluster"),
        Icon(MacIconGlyph.Cpu, "Cpu", MacIconCategory.Developer, "processor", "silicon", "hardware", "compute", "core"),
        Icon(MacIconGlyph.MemoryStick, "MemoryStick", MacIconCategory.Developer, "ram", "dimm", "hardware", "memory"),
        Icon(MacIconGlyph.Chip, "Chip", MacIconCategory.Developer, "ic", "microchip", "circuit", "hardware", "soc"),
        Icon(MacIconGlyph.HardDriveDownload, "HardDriveDownload", MacIconCategory.Developer, "install", "disk", "save", "backup", "local"),
        Icon(MacIconGlyph.Cloud, "Cloud", MacIconCategory.Developer, "icloud", "remote", "online", "storage", "weather"),
        Icon(MacIconGlyph.CloudUpload, "CloudUpload", MacIconCategory.Developer, "deploy", "backup", "push", "sync", "icloud"),
        Icon(MacIconGlyph.CloudDownload, "CloudDownload", MacIconCategory.Developer, "fetch", "pull", "restore", "sync", "icloud"),
        Icon(MacIconGlyph.CloudOff, "CloudOff", MacIconCategory.Developer, "offline", "disconnected", "local", "no-network"),
        Icon(MacIconGlyph.CloudCheck, "CloudCheck", MacIconCategory.Developer, "synced", "ready", "backedup", "icloud"),
        Icon(MacIconGlyph.Globe, "Globe", MacIconCategory.Developer, "web", "internet", "world", "language", "i18n"),
        Icon(MacIconGlyph.Wifi, "Wifi", MacIconCategory.Developer, "wireless", "network", "internet", "signal", "wlan"),
        Icon(MacIconGlyph.WifiOff, "WifiOff", MacIconCategory.Developer, "offline", "disconnected", "network", "no-wifi"),
        Icon(MacIconGlyph.Bluetooth, "Bluetooth", MacIconCategory.Developer, "wireless", "pairing", "peripheral", "device"),
        Icon(MacIconGlyph.Usb, "Usb", MacIconCategory.Developer, "port", "cable", "peripheral", "connector", "drive"),
        Icon(MacIconGlyph.Plug, "Plug", MacIconCategory.Developer, "plugin", "extension", "connect", "power", "adapter"),
        Icon(MacIconGlyph.Webhook, "Webhook", MacIconCategory.Developer, "callback", "event", "http", "automation", "trigger"),
        Icon(MacIconGlyph.Key, "Key", MacIconCategory.Developer, "secret", "token", "ssh", "password", "auth"),
        Icon(MacIconGlyph.Api, "Api", MacIconCategory.Developer, "rest", "endpoint", "sdk", "interface", "service"),
        Icon(MacIconGlyph.Binary, "Binary", MacIconCategory.Developer, "bits", "hex", "bytes", "lowlevel", "data"),
        Icon(MacIconGlyph.Regex, "Regex", MacIconCategory.Developer, "pattern", "match", "search", "expression", "wildcard"),
        Icon(MacIconGlyph.Package, "Package", MacIconCategory.Developer, "nuget", "npm", "library", "dependency", "module"),
        Icon(MacIconGlyph.Box, "Box", MacIconCategory.Developer, "cube", "3d", "object", "container", "item"),
        Icon(MacIconGlyph.Boxes, "Boxes", MacIconCategory.Developer, "modules", "inventory", "bundle", "microservices"),
        Icon(MacIconGlyph.Container, "Container", MacIconCategory.Developer, "docker", "pod", "sandbox", "shipping", "runtime"),
        Icon(MacIconGlyph.Workflow, "Workflow", MacIconCategory.Developer, "automation", "flow", "diagram", "actions", "ci"),

        // --- Security & Status ---
        Icon(MacIconGlyph.Shield, "Shield", MacIconCategory.Security, "security", "protect", "guard", "defense", "privacy"),
        Icon(MacIconGlyph.Lock, "Lock", MacIconCategory.Security, "private", "secure", "encrypted", "password", "closed"),
        Icon(MacIconGlyph.Unlock, "Unlock", MacIconCategory.Security, "open", "access", "decrypted", "public"),
        Icon(MacIconGlyph.KeyRound, "KeyRound", MacIconCategory.Security, "passkey", "credential", "login", "auth", "secret"),
        Icon(MacIconGlyph.Fingerprint, "Fingerprint", MacIconCategory.Security, "touchid", "biometric", "identity", "auth"),
        Icon(MacIconGlyph.ShieldCheck, "ShieldCheck", MacIconCategory.Security, "safe", "protected", "verified", "antivirus", "trusted"),
        Icon(MacIconGlyph.ShieldAlert, "ShieldAlert", MacIconCategory.Security, "risk", "threat", "warning", "vulnerability"),
        Icon(MacIconGlyph.ShieldOff, "ShieldOff", MacIconCategory.Security, "unprotected", "disabled", "insecure", "bypass"),
        Icon(MacIconGlyph.Eye, "Eye", MacIconCategory.Security, "view", "show", "visible", "preview", "watch"),
        Icon(MacIconGlyph.EyeOff, "EyeOff", MacIconCategory.Security, "hide", "hidden", "private", "mask", "password"),
        Icon(MacIconGlyph.CheckCircle, "CheckCircle", MacIconCategory.Security, "success", "complete", "valid", "passed", "ok"),
        Icon(MacIconGlyph.XCircle, "XCircle", MacIconCategory.Security, "error", "failed", "close", "invalid", "cancel"),
        Icon(MacIconGlyph.AlertCircle, "AlertCircle", MacIconCategory.Security, "warning", "error", "attention", "problem"),
        Icon(MacIconGlyph.HelpCircle, "HelpCircle", MacIconCategory.Security, "question", "faq", "support", "docs", "guide"),
        Icon(MacIconGlyph.InfoCircle, "InfoCircle", MacIconCategory.Security, "information", "details", "tooltip", "about"),
        Icon(MacIconGlyph.PlusCircle, "PlusCircle", MacIconCategory.Security, "add", "create", "new", "insert"),
        Icon(MacIconGlyph.MinusCircle, "MinusCircle", MacIconCategory.Security, "remove", "delete", "subtract", "dnd"),
        Icon(MacIconGlyph.Ban, "Ban", MacIconCategory.Security, "block", "forbid", "prohibited", "deny", "stop"),
        Icon(MacIconGlyph.Verified, "Verified", MacIconCategory.Security, "authentic", "certified", "official", "seal", "check"),
        Icon(MacIconGlyph.Award, "Award", MacIconCategory.Security, "medal", "trophy", "prize", "achievement", "ribbon"),
        Icon(MacIconGlyph.BadgeCheck, "BadgeCheck", MacIconCategory.Security, "badge", "approved", "verified", "rosette", "seal"),
        Icon(MacIconGlyph.Flame, "Flame", MacIconCategory.Security, "hot", "trending", "fire", "streak", "burn"),
        Icon(MacIconGlyph.Zap, "Zap", MacIconCategory.Security, "fast", "lightning", "energy", "power", "instant"),
        Icon(MacIconGlyph.ZapOff, "ZapOff", MacIconCategory.Security, "flash", "off", "power", "disabled", "slow"),
        Icon(MacIconGlyph.Activity, "Activity", MacIconCategory.Security, "monitor", "health", "ecg", "metrics", "telemetry"),
        Icon(MacIconGlyph.Pulse, "Pulse", MacIconCategory.Security, "heartbeat", "live", "status", "vitals", "monitor"),

        // --- Time, Calendar & Weather ---
        Icon(MacIconGlyph.Sun, "Sun", MacIconCategory.TimeAndWeather, "light", "day", "bright", "theme", "weather"),
        Icon(MacIconGlyph.Moon, "Moon", MacIconCategory.TimeAndWeather, "dark", "night", "sleep", "theme", "weather"),
        Icon(MacIconGlyph.Calendar, "Calendar", MacIconCategory.TimeAndWeather, "date", "schedule", "event", "month"),
        Icon(MacIconGlyph.CalendarDays, "CalendarDays", MacIconCategory.TimeAndWeather, "schedule", "planner", "month", "dates"),
        Icon(MacIconGlyph.CalendarPlus, "CalendarPlus", MacIconCategory.TimeAndWeather, "schedule", "add", "event", "appointment"),
        Icon(MacIconGlyph.CalendarCheck, "CalendarCheck", MacIconCategory.TimeAndWeather, "confirmed", "booked", "event", "done"),
        Icon(MacIconGlyph.Clock, "Clock", MacIconCategory.TimeAndWeather, "time", "watch", "hour", "recent", "schedule"),
        Icon(MacIconGlyph.Timer, "Timer", MacIconCategory.TimeAndWeather, "countdown", "duration", "interval", "clock"),
        Icon(MacIconGlyph.Hourglass, "Hourglass", MacIconCategory.TimeAndWeather, "wait", "loading", "pending", "sand", "timeout"),
        Icon(MacIconGlyph.Stopwatch, "Stopwatch", MacIconCategory.TimeAndWeather, "lap", "speed", "benchmark", "chronometer"),
        Icon(MacIconGlyph.AlarmClock, "AlarmClock", MacIconCategory.TimeAndWeather, "wakeup", "reminder", "morning", "ring"),
        Icon(MacIconGlyph.History, "History", MacIconCategory.TimeAndWeather, "recent", "past", "log", "timeline", "backup"),
        Icon(MacIconGlyph.Sunrise, "Sunrise", MacIconCategory.TimeAndWeather, "morning", "dawn", "daybreak", "weather"),
        Icon(MacIconGlyph.Sunset, "Sunset", MacIconCategory.TimeAndWeather, "evening", "dusk", "twilight", "weather"),
        Icon(MacIconGlyph.CloudRain, "CloudRain", MacIconCategory.TimeAndWeather, "rain", "shower", "storm", "weather"),
        Icon(MacIconGlyph.CloudSnow, "CloudSnow", MacIconCategory.TimeAndWeather, "snow", "winter", "cold", "weather"),
        Icon(MacIconGlyph.Wind, "Wind", MacIconCategory.TimeAndWeather, "breeze", "air", "gust", "weather"),
        Icon(MacIconGlyph.Thermometer, "Thermometer", MacIconCategory.TimeAndWeather, "temperature", "heat", "cold", "weather"),
        Icon(MacIconGlyph.Droplet, "Droplet", MacIconCategory.TimeAndWeather, "water", "humidity", "rain", "liquid", "opacity"),
        Icon(MacIconGlyph.Umbrella, "Umbrella", MacIconCategory.TimeAndWeather, "rain", "protection", "shelter", "weather"),

        // --- Data, Charts & Layout ---
        Icon(MacIconGlyph.Sliders, "Sliders", MacIconCategory.DataAndLayout, "controls", "adjust", "equalizer", "tune", "filter"),
        Icon(MacIconGlyph.BarChart, "BarChart", MacIconCategory.DataAndLayout, "analytics", "graph", "metrics", "stats", "histogram"),
        Icon(MacIconGlyph.BarChart2, "BarChart2", MacIconCategory.DataAndLayout, "columns", "ranking", "analytics", "metrics", "stats"),
        Icon(MacIconGlyph.LineChart, "LineChart", MacIconCategory.DataAndLayout, "series", "graph", "analytics", "trend", "plot"),
        Icon(MacIconGlyph.PieChart, "PieChart", MacIconCategory.DataAndLayout, "ratio", "breakdown", "share", "analytics", "donut"),
        Icon(MacIconGlyph.AreaChart, "AreaChart", MacIconCategory.DataAndLayout, "volume", "graph", "analytics", "filled", "series"),
        Icon(MacIconGlyph.TrendingUp, "TrendingUp", MacIconCategory.DataAndLayout, "growth", "profit", "increase", "bull", "chart"),
        Icon(MacIconGlyph.TrendingDown, "TrendingDown", MacIconCategory.DataAndLayout, "decline", "loss", "decrease", "drop", "chart"),
        Icon(MacIconGlyph.Gauge, "Gauge", MacIconCategory.DataAndLayout, "speed", "performance", "meter", "dial", "benchmark"),
        Icon(MacIconGlyph.Table, "Table", MacIconCategory.DataAndLayout, "datagrid", "rows", "columns", "spreadsheet", "matrix"),
        Icon(MacIconGlyph.Grid, "Grid", MacIconCategory.DataAndLayout, "layout", "matrix", "cells", "guide", "snap"),
        Icon(MacIconGlyph.Columns, "Columns", MacIconCategory.DataAndLayout, "split", "two", "layout", "compare", "panes"),
        Icon(MacIconGlyph.Rows, "Rows", MacIconCategory.DataAndLayout, "stack", "horizontal", "layout", "panes"),
        Icon(MacIconGlyph.LayoutDashboard, "LayoutDashboard", MacIconCategory.DataAndLayout, "bento", "widgets", "overview", "cards"),
        Icon(MacIconGlyph.LayoutList, "LayoutList", MacIconCategory.DataAndLayout, "items", "feed", "view", "details"),
        Icon(MacIconGlyph.LayoutGrid, "LayoutGrid", MacIconCategory.DataAndLayout, "launchpad", "gallery", "thumbnails", "apps"),
        Icon(MacIconGlyph.SplitHorizontal, "SplitHorizontal", MacIconCategory.DataAndLayout, "resize", "panes", "divider", "columns"),
        Icon(MacIconGlyph.SplitVertical, "SplitVertical", MacIconCategory.DataAndLayout, "resize", "panes", "divider", "rows"),
        Icon(MacIconGlyph.Kanban, "Kanban", MacIconCategory.DataAndLayout, "board", "agile", "columns", "tasks", "scrum"),
        Icon(MacIconGlyph.Filter, "Filter", MacIconCategory.DataAndLayout, "funnel", "refine", "criteria", "query"),
        Icon(MacIconGlyph.FilterX, "FilterX", MacIconCategory.DataAndLayout, "clear", "reset", "funnel", "remove"),
        Icon(MacIconGlyph.SortAsc, "SortAsc", MacIconCategory.DataAndLayout, "ascending", "order", "az", "arrange"),
        Icon(MacIconGlyph.SortDesc, "SortDesc", MacIconCategory.DataAndLayout, "descending", "order", "za", "arrange"),
        Icon(MacIconGlyph.SlidersHorizontal, "SlidersHorizontal", MacIconCategory.DataAndLayout, "mixer", "tune", "settings", "faders"),
        Icon(MacIconGlyph.ZoomIn, "ZoomIn", MacIconCategory.DataAndLayout, "magnify", "enlarge", "plus", "scale"),
        Icon(MacIconGlyph.ZoomOut, "ZoomOut", MacIconCategory.DataAndLayout, "minify", "shrink", "minus", "scale"),
        Icon(MacIconGlyph.Crosshair, "Crosshair", MacIconCategory.DataAndLayout, "locate", "center", "aim", "precision", "gps"),
        Icon(MacIconGlyph.Target, "Target", MacIconCategory.DataAndLayout, "goal", "bullseye", "focus", "objective"),
        Icon(MacIconGlyph.Move, "Move", MacIconCategory.DataAndLayout, "drag", "pan", "reposition", "arrows"),
        Icon(MacIconGlyph.GripVertical, "GripVertical", MacIconCategory.DataAndLayout, "drag", "handle", "reorder", "dots"),
        Icon(MacIconGlyph.GripHorizontal, "GripHorizontal", MacIconCategory.DataAndLayout, "drag", "handle", "splitter", "dots"),
        Icon(MacIconGlyph.Pin, "Pin", MacIconCategory.DataAndLayout, "sticky", "attach", "keep", "thumbtack"),
        Icon(MacIconGlyph.PinOff, "PinOff", MacIconCategory.DataAndLayout, "unpin", "detach", "release", "thumbtack"),

        // --- Devices, Commerce & Misc ---
        Icon(MacIconGlyph.Monitor, "Monitor", MacIconCategory.DevicesAndCommerce, "display", "screen", "imac", "desktop"),
        Icon(MacIconGlyph.Laptop, "Laptop", MacIconCategory.DevicesAndCommerce, "macbook", "notebook", "computer", "portable"),
        Icon(MacIconGlyph.Tablet, "Tablet", MacIconCategory.DevicesAndCommerce, "ipad", "slate", "touch", "device"),
        Icon(MacIconGlyph.Smartphone, "Smartphone", MacIconCategory.DevicesAndCommerce, "iphone", "mobile", "phone", "handset"),
        Icon(MacIconGlyph.Watch, "Watch", MacIconCategory.DevicesAndCommerce, "wearable", "smartwatch", "time", "wrist"),
        Icon(MacIconGlyph.Tv, "Tv", MacIconCategory.DevicesAndCommerce, "television", "screen", "media", "appletv"),
        Icon(MacIconGlyph.Keyboard, "Keyboard", MacIconCategory.DevicesAndCommerce, "typing", "input", "keys", "shortcuts"),
        Icon(MacIconGlyph.Mouse, "Mouse", MacIconCategory.DevicesAndCommerce, "pointer", "cursor", "scroll", "click"),
        Icon(MacIconGlyph.Printer, "Printer", MacIconCategory.DevicesAndCommerce, "print", "paper", "hardcopy", "office"),
        Icon(MacIconGlyph.Scanner, "Scanner", MacIconCategory.DevicesAndCommerce, "scan", "digitize", "document", "ocr"),
        Icon(MacIconGlyph.Battery, "Battery", MacIconCategory.DevicesAndCommerce, "power", "charge", "energy", "full"),
        Icon(MacIconGlyph.BatteryCharging, "BatteryCharging", MacIconCategory.DevicesAndCommerce, "power", "plugged", "fast", "charge"),
        Icon(MacIconGlyph.BatteryLow, "BatteryLow", MacIconCategory.DevicesAndCommerce, "power", "empty", "warning", "drain"),
        Icon(MacIconGlyph.Power, "Power", MacIconCategory.DevicesAndCommerce, "shutdown", "sleep", "on", "off", "standby"),
        Icon(MacIconGlyph.CreditCard, "CreditCard", MacIconCategory.DevicesAndCommerce, "payment", "billing", "card", "checkout"),
        Icon(MacIconGlyph.Wallet, "Wallet", MacIconCategory.DevicesAndCommerce, "applepay", "money", "balance", "cards"),
        Icon(MacIconGlyph.ShoppingCart, "ShoppingCart", MacIconCategory.DevicesAndCommerce, "checkout", "buy", "store", "ecommerce"),
        Icon(MacIconGlyph.ShoppingBag, "ShoppingBag", MacIconCategory.DevicesAndCommerce, "purchase", "retail", "store", "order"),
        Icon(MacIconGlyph.Tag, "Tag", MacIconCategory.DevicesAndCommerce, "label", "price", "category", "badge"),
        Icon(MacIconGlyph.Tags, "Tags", MacIconCategory.DevicesAndCommerce, "labels", "keywords", "taxonomy", "prices"),
        Icon(MacIconGlyph.Receipt, "Receipt", MacIconCategory.DevicesAndCommerce, "invoice", "bill", "order", "summary"),
        Icon(MacIconGlyph.Percent, "Percent", MacIconCategory.DevicesAndCommerce, "discount", "sale", "rate", "ratio"),
        Icon(MacIconGlyph.DollarSign, "DollarSign", MacIconCategory.DevicesAndCommerce, "currency", "money", "price", "revenue"),
        Icon(MacIconGlyph.Briefcase, "Briefcase", MacIconCategory.DevicesAndCommerce, "work", "business", "job", "portfolio"),
        Icon(MacIconGlyph.Building, "Building", MacIconCategory.DevicesAndCommerce, "office", "company", "enterprise", "organization"),
        Icon(MacIconGlyph.Store, "Store", MacIconCategory.DevicesAndCommerce, "shop", "market", "appstore", "retail"),
        Icon(MacIconGlyph.Truck, "Truck", MacIconCategory.DevicesAndCommerce, "shipping", "delivery", "logistics", "freight"),
        Icon(MacIconGlyph.Lightbulb, "Lightbulb", MacIconCategory.DevicesAndCommerce, "idea", "tip", "hint", "insight", "smart"),
        Icon(MacIconGlyph.Book, "Book", MacIconCategory.DevicesAndCommerce, "manual", "guide", "library", "docs"),
        Icon(MacIconGlyph.BookOpen, "BookOpen", MacIconCategory.DevicesAndCommerce, "read", "documentation", "wiki", "learning"),
        Icon(MacIconGlyph.GraduationCap, "GraduationCap", MacIconCategory.DevicesAndCommerce, "education", "course", "tutorial", "school"),
        Icon(MacIconGlyph.Coffee, "Coffee", MacIconCategory.DevicesAndCommerce, "cafe", "break", "sponsor", "cup", "drink"),
        Icon(MacIconGlyph.Wrench, "Wrench", MacIconCategory.DevicesAndCommerce, "tool", "repair", "fix", "maintenance", "utility"),
        Icon(MacIconGlyph.Hammer, "Hammer", MacIconCategory.DevicesAndCommerce, "build", "compile", "construct", "tool"),
        Icon(MacIconGlyph.Cog, "Cog", MacIconCategory.DevicesAndCommerce, "wheel", "mechanism", "engine", "gear", "mechanical"),
        Icon(MacIconGlyph.Rocket, "Rocket", MacIconCategory.DevicesAndCommerce, "launch", "deploy", "release", "startup", "boost"),
        Icon(MacIconGlyph.Sparkle, "Sparkle", MacIconCategory.DevicesAndCommerce, "star", "ai", "glint", "highlight", "new"),
        Icon(MacIconGlyph.Magnet, "Magnet", MacIconCategory.DevicesAndCommerce, "snap", "attract", "sticky", "dock"),
        Icon(MacIconGlyph.Puzzle, "Puzzle", MacIconCategory.DevicesAndCommerce, "extension", "addon", "plugin", "module", "piece"),
        Icon(MacIconGlyph.Anchor, "Anchor", MacIconCategory.DevicesAndCommerce, "pin", "dock", "link", "stable", "maritime"),
        Icon(MacIconGlyph.Crown, "Crown", MacIconCategory.DevicesAndCommerce, "pro", "premium", "vip", "admin", "king"),
        Icon(MacIconGlyph.Gift, "Gift", MacIconCategory.DevicesAndCommerce, "present", "reward", "bonus", "surprise"),
        Icon(MacIconGlyph.Smile, "Smile", MacIconCategory.DevicesAndCommerce, "happy", "emoji", "positive", "feedback", "face"),
        Icon(MacIconGlyph.Frown, "Frown", MacIconCategory.DevicesAndCommerce, "sad", "unhappy", "negative", "feedback", "face"),
        Icon(MacIconGlyph.Meh, "Meh", MacIconCategory.DevicesAndCommerce, "neutral", "okay", "average", "feedback", "face")
    };
}
