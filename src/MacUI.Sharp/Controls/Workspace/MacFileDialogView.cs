using System.Globalization;
using System.IO;
using System.Security;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Compatibility;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Operating mode for <see cref="MacFileDialogView"/> matching native macOS Open, Save, and Choose Folder sheets.
/// </summary>
public enum MacFileDialogMode
{
    OpenFile = 0,
    SaveFile = 1,
    SelectFolder = 2
}

/// <summary>
/// Immutable directory or file entry displayed in <see cref="MacFileDialogView"/>.
/// </summary>
public sealed record MacFileEntry(
    string Name,
    string FullPath,
    bool IsDirectory,
    long SizeBytes = 0,
    DateTime? ModifiedUtc = null,
    string? Kind = null);

/// <summary>
/// File-system abstraction backing <see cref="MacFileDialogView"/> so real OS disks and deterministic
/// virtual trees share one identical macOS Finder dialog experience.
/// </summary>
public interface IMacFileSystemProvider
{
    IReadOnlyList<MacFileEntry> GetEntries(string directoryPath);
    IReadOnlyList<(string Name, string Path, MacIconGlyph Icon)> GetFavoriteLocations();
    string GetParentPath(string path);
    bool DirectoryExists(string path);
}

/// <summary>
/// Cross-platform real OS file-system provider backed by <see cref="DirectoryInfo"/> for Windows and Linux,
/// safely handling permission errors and unreadable system entries.
/// </summary>
public sealed class LocalFileSystemProvider : IMacFileSystemProvider
{
    public IReadOnlyList<MacFileEntry> GetEntries(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
            return Array.Empty<MacFileEntry>();

        var directories = new List<MacFileEntry>();
        var files = new List<MacFileEntry>();

        try
        {
            var dirInfo = new DirectoryInfo(directoryPath);
            if (!dirInfo.Exists)
                return Array.Empty<MacFileEntry>();

            FileSystemInfo[] items;
            try
            {
                items = dirInfo.GetFileSystemInfos();
            }
            catch (UnauthorizedAccessException)
            {
                return Array.Empty<MacFileEntry>();
            }
            catch (DirectoryNotFoundException)
            {
                return Array.Empty<MacFileEntry>();
            }
            catch (IOException)
            {
                return Array.Empty<MacFileEntry>();
            }
            catch (SecurityException)
            {
                return Array.Empty<MacFileEntry>();
            }

            for (int i = 0; i < items.Length; i++)
            {
                FileSystemInfo item = items[i];
                try
                {
                    // Skip hidden OS system entries starting with '.' on Unix or Hidden+System attributes
                    FileAttributes attrs = item.Attributes;
                    if ((attrs & FileAttributes.System) != 0)
                        continue;

                    DateTime? modified = null;
                    try
                    {
                        modified = item.LastWriteTimeUtc;
                    }
                    catch
                    {
                        // Ignore unreadable timestamps
                    }

                    if (item is DirectoryInfo subDir)
                    {
                        directories.Add(new MacFileEntry(
                            subDir.Name,
                            subDir.FullName,
                            IsDirectory: true,
                            SizeBytes: 0,
                            ModifiedUtc: modified,
                            Kind: "Folder"));
                    }
                    else if (item is FileInfo file)
                    {
                        long size = 0;
                        try
                        {
                            size = file.Length;
                        }
                        catch
                        {
                            // Ignore unreadable lengths
                        }

                        files.Add(new MacFileEntry(
                            file.Name,
                            file.FullName,
                            IsDirectory: false,
                            SizeBytes: size,
                            ModifiedUtc: modified,
                            Kind: DescribeFileKind(file.Name)));
                    }
                }
                catch
                {
                    // Skip inaccessible file-system entries safely
                }
            }
        }
        catch
        {
            return Array.Empty<MacFileEntry>();
        }

        directories.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        files.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

        var result = new List<MacFileEntry>(directories.Count + files.Count);
        result.AddRange(directories);
        result.AddRange(files);
        return result;
    }

    public IReadOnlyList<(string Name, string Path, MacIconGlyph Icon)> GetFavoriteLocations()
    {
        var favorites = new List<(string Name, string Path, MacIconGlyph Icon)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string name, string? path, MacIconGlyph icon)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            try
            {
                string full = Path.GetFullPath(path!);
                if (Directory.Exists(full) && seen.Add(full))
                {
                    favorites.Add((name, full, icon));
                }
            }
            catch
            {
                // Ignore invalid or inaccessible special folders
            }
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        TryAdd("Home", home, MacIconGlyph.Overview);
        TryAdd("Desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), MacIconGlyph.Layers);
        TryAdd("Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), MacIconGlyph.Folder);
        if (!string.IsNullOrWhiteSpace(home))
        {
            TryAdd("Downloads", Path.Combine(home, "Downloads"), MacIconGlyph.Sparkles);
        }

        if (favorites.Count == 0)
        {
            TryAdd("Current", Environment.CurrentDirectory, MacIconGlyph.Folder);
        }

        return favorites;
    }

    public string GetParentPath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return string.Empty;

        try
        {
            string full = Path.GetFullPath(path);
            string? root = Path.GetPathRoot(full);
            if (!string.IsNullOrEmpty(root) &&
                string.Equals(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    root!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase))
            {
                return root!;
            }

            DirectoryInfo? parent = Directory.GetParent(full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            return parent != null ? parent.FullName : full;
        }
        catch
        {
            return path;
        }
    }

    public bool DirectoryExists(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            return Directory.Exists(path);
        }
        catch
        {
            return false;
        }
    }

    internal static string DescribeFileKind(string fileName)
    {
        string ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        return ext switch
        {
            ".cs" => "C# Source",
            ".csproj" or ".sln" or ".props" => "Project File",
            ".json" => "JSON Document",
            ".xml" or ".xaml" => "XML Document",
            ".md" => "Markdown",
            ".txt" or ".log" => "Plain Text",
            ".pdf" => "PDF Document",
            ".png" => "PNG Image",
            ".jpg" or ".jpeg" => "JPEG Image",
            ".svg" => "SVG Vector",
            ".csv" => "CSV Spreadsheet",
            ".zip" or ".tar" or ".gz" or ".dmg" => "Archive",
            ".mp4" or ".mov" => "Movie",
            ".mp3" or ".wav" or ".m4a" => "Audio",
            "" => "Document",
            _ => ext.Substring(1).ToUpperInvariant() + " File"
        };
    }
}

/// <summary>
/// Deterministic in-memory file-system provider designed for interactive demos and headless unit tests.
/// Supports POSIX-style virtual paths and includes an optional pre-populated macOS home directory layout.
/// </summary>
public sealed class VirtualFileSystemProvider : IMacFileSystemProvider
{
    private readonly Dictionary<string, DirectoryRecord> _directories = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<MacFileEntry>> _filesByDirectory = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<(string Name, string Path, MacIconGlyph Icon)> _favorites = new();

    public VirtualFileSystemProvider()
        : this(populateSampleData: true)
    {
    }

    public VirtualFileSystemProvider(bool populateSampleData)
    {
        EnsureDirectoryInternal("/", new DateTime(2026, 1, 10, 9, 0, 0, DateTimeKind.Utc));
        if (populateSampleData)
        {
            PopulateDefaultMacTree();
        }
    }

    public void Clear()
    {
        _directories.Clear();
        _filesByDirectory.Clear();
        _favorites.Clear();
        EnsureDirectoryInternal("/", new DateTime(2026, 1, 10, 9, 0, 0, DateTimeKind.Utc));
    }

    public VirtualFileSystemProvider AddDirectory(string directoryPath, DateTime? modifiedUtc = null)
    {
        string normalized = NormalizePath(directoryPath);
        EnsureDirectoryInternal(normalized, modifiedUtc ?? new DateTime(2026, 3, 18, 10, 30, 0, DateTimeKind.Utc));
        return this;
    }

    public VirtualFileSystemProvider AddFile(
        string fullPath,
        long sizeBytes = 0,
        DateTime? modifiedUtc = null,
        string? kind = null)
    {
        string normalized = NormalizePath(fullPath);
        string parent = GetParentPath(normalized);
        string name = ExtractName(normalized);
        if (string.IsNullOrEmpty(name))
            return this;

        EnsureDirectoryInternal(parent, modifiedUtc ?? new DateTime(2026, 3, 18, 10, 30, 0, DateTimeKind.Utc));
        if (!_filesByDirectory.TryGetValue(parent, out List<MacFileEntry>? list))
        {
            list = new List<MacFileEntry>();
            _filesByDirectory[parent] = list;
        }

        for (int i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                list.RemoveAt(i);
                break;
            }
        }

        list.Add(new MacFileEntry(
            name,
            normalized,
            IsDirectory: false,
            SizeBytes: Math.Max(0, sizeBytes),
            ModifiedUtc: modifiedUtc ?? new DateTime(2026, 3, 20, 14, 15, 0, DateTimeKind.Utc),
            Kind: kind ?? LocalFileSystemProvider.DescribeFileKind(name)));
        return this;
    }

    public VirtualFileSystemProvider AddFavorite(string name, string directoryPath, MacIconGlyph icon = MacIconGlyph.Folder)
    {
        string normalized = NormalizePath(directoryPath);
        EnsureDirectoryInternal(normalized, new DateTime(2026, 3, 18, 10, 30, 0, DateTimeKind.Utc));

        for (int i = 0; i < _favorites.Count; i++)
        {
            if (string.Equals(_favorites[i].Path, normalized, StringComparison.OrdinalIgnoreCase))
            {
                _favorites[i] = (name, normalized, icon);
                return this;
            }
        }

        _favorites.Add((name, normalized, icon));
        return this;
    }

    public IReadOnlyList<MacFileEntry> GetEntries(string directoryPath)
    {
        string normalized = NormalizePath(directoryPath);
        if (!_directories.ContainsKey(normalized))
            return Array.Empty<MacFileEntry>();

        var subDirs = new List<MacFileEntry>();
        foreach (KeyValuePair<string, DirectoryRecord> kvp in _directories)
        {
            if (string.Equals(kvp.Key, normalized, StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.Equals(GetParentPath(kvp.Key), normalized, StringComparison.OrdinalIgnoreCase))
            {
                subDirs.Add(new MacFileEntry(
                    kvp.Value.Name,
                    kvp.Value.FullPath,
                    IsDirectory: true,
                    SizeBytes: 0,
                    ModifiedUtc: kvp.Value.ModifiedUtc,
                    Kind: "Folder"));
            }
        }

        subDirs.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));

        var files = new List<MacFileEntry>();
        if (_filesByDirectory.TryGetValue(normalized, out List<MacFileEntry>? dirFiles))
        {
            files.AddRange(dirFiles);
            files.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name));
        }

        var result = new List<MacFileEntry>(subDirs.Count + files.Count);
        result.AddRange(subDirs);
        result.AddRange(files);
        return result;
    }

    public IReadOnlyList<(string Name, string Path, MacIconGlyph Icon)> GetFavoriteLocations() => _favorites;

    public string GetParentPath(string path)
    {
        string normalized = NormalizePath(path);
        if (string.Equals(normalized, "/", StringComparison.Ordinal))
            return "/";

        int lastSlash = normalized.LastIndexOf('/');
        if (lastSlash <= 0)
            return "/";

        return normalized.Substring(0, lastSlash);
    }

    public bool DirectoryExists(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        return _directories.ContainsKey(NormalizePath(path));
    }

    public static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "/";

        string cleaned = path.Trim().Replace('\\', '/');
        while (cleaned.IndexOf("//", StringComparison.Ordinal) >= 0)
        {
            cleaned = cleaned.Replace("//", "/");
        }

        if (cleaned.Length == 0 || cleaned[0] != '/')
            cleaned = "/" + cleaned;

        if (cleaned.Length > 1 && cleaned[cleaned.Length - 1] == '/')
            cleaned = cleaned.Substring(0, cleaned.Length - 1);

        return cleaned;
    }

    private static string ExtractName(string normalizedPath)
    {
        if (string.Equals(normalizedPath, "/", StringComparison.Ordinal))
            return "/";

        int lastSlash = normalizedPath.LastIndexOf('/');
        return lastSlash >= 0 && lastSlash + 1 < normalizedPath.Length
            ? normalizedPath.Substring(lastSlash + 1)
            : normalizedPath;
    }

    private void EnsureDirectoryInternal(string normalizedPath, DateTime modifiedUtc)
    {
        if (_directories.ContainsKey(normalizedPath))
            return;

        if (!string.Equals(normalizedPath, "/", StringComparison.Ordinal))
        {
            string parent = GetParentPath(normalizedPath);
            if (!string.Equals(parent, normalizedPath, StringComparison.OrdinalIgnoreCase))
            {
                EnsureDirectoryInternal(parent, modifiedUtc);
            }
        }

        _directories[normalizedPath] = new DirectoryRecord(ExtractName(normalizedPath), normalizedPath, modifiedUtc);
    }

    private void PopulateDefaultMacTree()
    {
        DateTime baseDate = new(2026, 4, 2, 16, 20, 0, DateTimeKind.Utc);

        AddDirectory("/Users/alex/Desktop", baseDate.AddHours(-3));
        AddDirectory("/Users/alex/Documents", baseDate.AddHours(-2));
        AddDirectory("/Users/alex/Documents/Projects", baseDate.AddHours(-1));
        AddDirectory("/Users/alex/Documents/Design System", baseDate.AddDays(-1));
        AddDirectory("/Users/alex/Downloads", baseDate.AddHours(-5));

        AddFile("/Users/alex/Desktop/Quarterly Roadmap.pdf", 2_480_120, baseDate.AddHours(-4), "PDF Document");
        AddFile("/Users/alex/Desktop/Liquid Glass Preview.png", 1_640_900, baseDate.AddHours(-2), "PNG Image");
        AddFile("/Users/alex/Desktop/Design Notes.md", 14_320, baseDate.AddMinutes(-35), "Markdown");

        AddFile("/Users/alex/Documents/Architecture.md", 28_640, baseDate.AddHours(-6), "Markdown");
        AddFile("/Users/alex/Documents/Release Checklist.txt", 4_120, baseDate.AddDays(-2), "Plain Text");
        AddFile("/Users/alex/Documents/Benchmarks 2026.csv", 192_400, baseDate.AddDays(-3), "CSV Spreadsheet");

        AddFile("/Users/alex/Documents/Projects/MacUI.Sharp.sln", 6_840, baseDate.AddHours(-1), "Project File");
        AddFile("/Users/alex/Documents/Projects/Program.cs", 12_910, baseDate.AddMinutes(-20), "C# Source");
        AddFile("/Users/alex/Documents/Projects/ThemeTokens.json", 9_450, baseDate.AddMinutes(-45), "JSON Document");

        AddFile("/Users/alex/Documents/Design System/HIG Palette.json", 18_200, baseDate.AddDays(-1), "JSON Document");
        AddFile("/Users/alex/Documents/Design System/Typography Scale.pdf", 3_120_500, baseDate.AddDays(-4), "PDF Document");

        AddFile("/Users/alex/Downloads/SF-Pro-Fonts.dmg", 14_820_000, baseDate.AddDays(-2), "Archive");
        AddFile("/Users/alex/Downloads/Xcode-16-ReleaseNotes.pdf", 4_310_200, baseDate.AddDays(-5), "PDF Document");
        AddFile("/Users/alex/Downloads/screenshot-tahoe.png", 982_400, baseDate.AddHours(-7), "PNG Image");

        AddFavorite("Home", "/Users/alex", MacIconGlyph.Overview);
        AddFavorite("Desktop", "/Users/alex/Desktop", MacIconGlyph.Layers);
        AddFavorite("Documents", "/Users/alex/Documents", MacIconGlyph.Folder);
        AddFavorite("Downloads", "/Users/alex/Downloads", MacIconGlyph.Sparkles);
    }

    private readonly record struct DirectoryRecord(string Name, string FullPath, DateTime ModifiedUtc);
}

/// <summary>
/// Authentic Apple macOS Finder Open/Save/Folder sheet view featuring a frosted glass Favorites sidebar,
/// Back/Up toolbar controls, interactive <see cref="MacBreadcrumb"/> path bar, live <see cref="MacSearchField"/>,
/// sortable Finder alternating file list with crisp vector folder &amp; document icons, Save filename bar,
/// and primary Cancel / Open(Save) action buttons.
/// </summary>
public sealed class MacFileDialogView : MacElement
{
    private const float ToolbarHeight = 46f;
    private const float SidebarWidth = 176f;
    private const float ColumnHeaderHeight = 26f;
    private const float RowHeight = 28f;
    private const float FavoriteRowHeight = 30f;
    private const float OpenFooterHeight = 52f;
    private const float SaveFooterHeight = 92f;

    private readonly List<MacFileEntry> _entries = new();
    private readonly List<MacFileEntry> _selectedEntries = new();
    private readonly Stack<string> _backHistory = new();
    private readonly List<(string Name, string Path, MacIconGlyph Icon, MacRect Rect)> _favoriteRects = new();

    private readonly MacBackButton _backButton;
    private readonly MacBreadcrumb _breadcrumb;
    private readonly MacSearchField _searchField;
    private readonly MacScrollBar _scrollBar;
    private readonly MacTextField _fileNameField;
    private readonly MacPushButton _cancelButton;
    private readonly MacPushButton _confirmButton;

    private IMacFileSystemProvider _fileSystem;
    private MacFileDialogMode _mode;
    private string _currentDirectory = string.Empty;
    private string _fileName = string.Empty;
    private string _searchQuery = string.Empty;
    private IReadOnlyList<string> _allowedExtensions = Array.Empty<string>();
    private MacFileEntry? _selectedEntry;
    private bool _allowMultiSelect;
    private string? _selectedPath;

    private SortColumn _sortColumn = SortColumn.Name;
    private bool _sortAscending = true;
    private float _scrollOffsetY;
    private float _maxScrollOffsetY;
    private bool _suppressFieldSync;
    private bool _suppressChildLayoutInvalidation;
    private bool _hasInitializedDirectory;

    // Layout rects
    private MacRect _toolbarRect = MacRect.Empty;
    private MacRect _upButtonRect = MacRect.Empty;
    private MacRect _sidebarRect = MacRect.Empty;
    private MacRect _listPaneRect = MacRect.Empty;
    private MacRect _columnHeaderRect = MacRect.Empty;
    private MacRect _listViewportRect = MacRect.Empty;
    private MacRect _footerRect = MacRect.Empty;
    private MacRect _saveLabelRect = MacRect.Empty;

    private float _colNameW;
    private float _colKindW;
    private float _colSizeW;
    private float _colDateW;

    // Hover & press state
    private bool _isUpHovered;
    private bool _isUpPressed;
    private int _hoveredFavoriteIndex = -1;
    private int _pressedFavoriteIndex = -1;
    private int _hoveredRowIndex = -1;
    private int _anchorSelectIndex = -1;

    public event Action<string?>? Confirmed;
    public event Action? Cancelled;
    public event Action<string>? DirectoryChanged;

    public MacFileDialogView()
        : this(null, MacFileDialogMode.OpenFile)
    {
    }

    public MacFileDialogView(
        IMacFileSystemProvider? fileSystem = null,
        MacFileDialogMode mode = MacFileDialogMode.OpenFile)
    {
        _fileSystem = fileSystem ?? new VirtualFileSystemProvider();
        _mode = mode;
        IsFocusable = true;
        ClipToBounds = true;

        _backButton = new MacBackButton(controlSize: ControlSize.Small)
        {
            ShowBackground = true,
            IsEnabled = false
        };
        _backButton.Clicked += () => NavigateBack();

        _breadcrumb = new MacBreadcrumb
        {
            ShowRootIcon = true,
            ShowBackground = true,
            MaxVisibleItems = 5,
            AutoNavigateOnClick = false
        };
        _breadcrumb.ItemClicked += (item, _) =>
        {
            if (!string.IsNullOrWhiteSpace(item.Id))
                NavigateTo(item.Id);
        };

        _searchField = new MacSearchField(MacLocalization.Current.Get("fileDialog.searchPlaceholder", "Search"))
        {
            Size = ControlSize.Small
        };
        _searchField.TextChanged += text =>
        {
            if (_suppressFieldSync) return;
            _searchQuery = text ?? string.Empty;
            RefreshEntries();
        };

        _scrollBar = new MacScrollBar();
        _scrollBar.OffsetChanged += OnScrollBarOffsetChanged;

        _fileNameField = new MacTextField(MacLocalization.Current.Get("fileDialog.untitled", "Untitled"))
        {
            Size = ControlSize.Regular
        };
        _fileNameField.TextChanged += text =>
        {
            if (_suppressFieldSync) return;
            _fileName = text ?? string.Empty;
            UpdateSelectedPathAndConfirmState();
            InvalidateVisual();
        };
        _fileNameField.Submitted += _ => Confirm();

        _cancelButton = new MacPushButton(MacLocalization.Current.Get("fileDialog.cancel", "Cancel"), MacButtonVariant.Secondary, ControlSize.Regular);
        _cancelButton.Clicked += Cancel;

        _confirmButton = new MacPushButton(ResolveConfirmButtonTitle(), MacButtonVariant.Primary, ControlSize.Regular);
        _confirmButton.Clicked += Confirm;

        AddChild(_backButton);
        AddChild(_breadcrumb);
        AddChild(_searchField);
        AddChild(_scrollBar);
        AddChild(_fileNameField);
        AddChild(_cancelButton);
        AddChild(_confirmButton);

        SyncModeChrome();
        InitializeStartDirectory();
    }

    public MacFileDialogMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            SyncModeChrome();
            RefreshEntries();
            UpdateSelectedPathAndConfirmState();
            if (!Bounds.IsEmpty)
                ArrangeOverride(Bounds);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public IMacFileSystemProvider FileSystem
    {
        get => _fileSystem;
        set
        {
            IMacFileSystemProvider next = value ?? throw new ArgumentNullException(nameof(value));
            if (ReferenceEquals(_fileSystem, next)) return;
            _fileSystem = next;
            _backHistory.Clear();
            _backButton.IsEnabled = false;
            if (!string.IsNullOrWhiteSpace(_currentDirectory) && _fileSystem.DirectoryExists(_currentDirectory))
            {
                RebuildBreadcrumb();
                RefreshEntries();
            }
            else
            {
                InitializeStartDirectory();
            }
            if (!Bounds.IsEmpty)
                ArrangeOverride(Bounds);
            InvalidateMeasure();
            InvalidateVisual();
        }
    }

    public string CurrentDirectory
    {
        get => _currentDirectory;
        set
        {
            if (!string.IsNullOrWhiteSpace(value))
                NavigateTo(value);
        }
    }

    public string FileName
    {
        get => _fileName;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_fileName, next, StringComparison.Ordinal)) return;
            _fileName = next;
            _suppressFieldSync = true;
            try
            {
                _fileNameField.Text = _fileName;
            }
            finally
            {
                _suppressFieldSync = false;
            }
            UpdateSelectedPathAndConfirmState();
            InvalidateVisual();
        }
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(_searchQuery, next, StringComparison.Ordinal)) return;
            _searchQuery = next;
            _suppressFieldSync = true;
            try
            {
                _searchField.Text = _searchQuery;
            }
            finally
            {
                _suppressFieldSync = false;
            }
            RefreshEntries();
        }
    }

    public IReadOnlyList<string> AllowedExtensions
    {
        get => _allowedExtensions;
        set
        {
            _allowedExtensions = value ?? Array.Empty<string>();
            RefreshEntries();
        }
    }

    public IReadOnlyList<MacFileEntry> Entries => _entries;

    public MacFileEntry? SelectedEntry
    {
        get => _selectedEntry;
        set => SelectEntry(value);
    }

    public IReadOnlyList<MacFileEntry> SelectedEntries => _selectedEntries;

    public bool AllowMultiSelect
    {
        get => _allowMultiSelect;
        set
        {
            if (_allowMultiSelect == value) return;
            _allowMultiSelect = value;
            if (!_allowMultiSelect && _selectedEntries.Count > 1 && _selectedEntry != null)
            {
                _selectedEntries.Clear();
                _selectedEntries.Add(_selectedEntry);
                InvalidateVisual();
            }
        }
    }

    public string? SelectedPath => _selectedPath;

    /// <summary>
    /// Navigates the dialog to <paramref name="directoryPath"/> if it exists in <see cref="FileSystem"/>.
    /// </summary>
    public bool NavigateTo(string directoryPath) => NavigateToInternal(directoryPath, pushHistory: true);

    /// <summary>
    /// Navigates one level up to the parent directory of <see cref="CurrentDirectory"/>.
    /// </summary>
    public bool NavigateUp()
    {
        if (string.IsNullOrWhiteSpace(_currentDirectory))
            return false;

        string parent = _fileSystem.GetParentPath(_currentDirectory);
        if (string.IsNullOrWhiteSpace(parent) ||
            string.Equals(parent, _currentDirectory, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return NavigateToInternal(parent, pushHistory: true);
    }

    /// <summary>
    /// Navigates back to the previously visited directory in the Finder navigation history stack.
    /// </summary>
    public bool NavigateBack()
    {
        while (_backHistory.Count > 0)
        {
            string previous = _backHistory.Pop();
            _backButton.IsEnabled = _backHistory.Count > 0;
            if (_fileSystem.DirectoryExists(previous) &&
                !string.Equals(previous, _currentDirectory, StringComparison.OrdinalIgnoreCase))
            {
                return NavigateToInternal(previous, pushHistory: false);
            }
        }

        _backButton.IsEnabled = false;
        return false;
    }

    /// <summary>
    /// Selects <paramref name="entry"/> (or clears selection when <see langword="null"/>) and updates <see cref="SelectedPath"/>.
    /// </summary>
    public void SelectEntry(MacFileEntry? entry)
    {
        _selectedEntry = entry;
        _selectedEntries.Clear();
        if (entry != null)
        {
            _selectedEntries.Add(entry);
            _anchorSelectIndex = FindEntryIndex(entry);
            if (_mode == MacFileDialogMode.SaveFile && !entry.IsDirectory)
            {
                FileName = entry.Name;
            }
        }
        else
        {
            _anchorSelectIndex = -1;
        }

        UpdateSelectedPathAndConfirmState();
        InvalidateVisual();
    }

    /// <summary>
    /// Confirms the dialog selection (or opens a selected folder in <see cref="MacFileDialogMode.OpenFile"/> mode)
    /// and raises <see cref="Confirmed"/> with <see cref="SelectedPath"/>.
    /// </summary>
    public void Confirm()
    {
        switch (_mode)
        {
            case MacFileDialogMode.OpenFile:
                if (_selectedEntry == null)
                    return;

                if (_selectedEntry.IsDirectory)
                {
                    NavigateTo(_selectedEntry.FullPath);
                    return;
                }

                _selectedPath = _selectedEntry.FullPath;
                Confirmed?.Invoke(_selectedPath);
                break;

            case MacFileDialogMode.SelectFolder:
                _selectedPath = _selectedEntry != null && _selectedEntry.IsDirectory
                    ? _selectedEntry.FullPath
                    : _currentDirectory;
                if (string.IsNullOrWhiteSpace(_selectedPath))
                    return;

                Confirmed?.Invoke(_selectedPath);
                break;

            case MacFileDialogMode.SaveFile:
            {
                string trimmed = (_fileName ?? string.Empty).Trim();
                if (trimmed.Length == 0)
                {
                    if (_selectedEntry != null && _selectedEntry.IsDirectory)
                    {
                        NavigateTo(_selectedEntry.FullPath);
                    }
                    return;
                }

                _selectedPath = CombineDirectoryAndFile(_currentDirectory, trimmed);
                Confirmed?.Invoke(_selectedPath);
                break;
            }
        }
    }

    /// <summary>
    /// Cancels the dialog and raises <see cref="Cancelled"/>.
    /// </summary>
    public void Cancel()
    {
        Cancelled?.Invoke();
    }

    private void InitializeStartDirectory()
    {
        IReadOnlyList<(string Name, string Path, MacIconGlyph Icon)> favorites = _fileSystem.GetFavoriteLocations();
        if (favorites.Count > 0 && _fileSystem.DirectoryExists(favorites[0].Path))
        {
            NavigateToInternal(favorites[0].Path, pushHistory: false, raiseEvent: false);
            return;
        }

        if (_fileSystem.DirectoryExists("/"))
        {
            NavigateToInternal("/", pushHistory: false, raiseEvent: false);
            return;
        }

        _currentDirectory = string.Empty;
        RefreshEntries();
    }

    private bool NavigateToInternal(string directoryPath, bool pushHistory, bool raiseEvent = true)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !_fileSystem.DirectoryExists(directoryPath))
            return false;

        string target = _fileSystem is VirtualFileSystemProvider
            ? VirtualFileSystemProvider.NormalizePath(directoryPath)
            : directoryPath;

        if (_hasInitializedDirectory &&
            string.Equals(_currentDirectory, target, StringComparison.OrdinalIgnoreCase))
            return true;

        if (pushHistory && _hasInitializedDirectory && !string.IsNullOrWhiteSpace(_currentDirectory) &&
            !string.Equals(_currentDirectory, target, StringComparison.OrdinalIgnoreCase))
        {
            _backHistory.Push(_currentDirectory);
        }

        _hasInitializedDirectory = true;

        _backButton.IsEnabled = _backHistory.Count > 0;
        _currentDirectory = target;
        _selectedEntry = null;
        _selectedEntries.Clear();
        _anchorSelectIndex = -1;
        _hoveredRowIndex = -1;
        _scrollOffsetY = 0f;

        RebuildBreadcrumb();
        RefreshEntries();
        UpdateSelectedPathAndConfirmState();
        InvalidateMeasure();
        InvalidateVisual();

        if (raiseEvent)
        {
            DirectoryChanged?.Invoke(_currentDirectory);
        }

        return true;
    }

    private void RebuildBreadcrumb()
    {
        var items = new List<MacBreadcrumbItem>();
        if (string.IsNullOrWhiteSpace(_currentDirectory))
        {
            _breadcrumb.ClearItems();
            return;
        }

        bool isPosix = _currentDirectory[0] == '/';
        if (isPosix)
        {
            string normalized = VirtualFileSystemProvider.NormalizePath(_currentDirectory);
            items.Add(new MacBreadcrumbItem("/", "Macintosh HD", MacIconGlyph.Folder));
            if (!string.Equals(normalized, "/", StringComparison.Ordinal))
            {
                string[] segments = normalized.Substring(1).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
                string acc = string.Empty;
                for (int i = 0; i < segments.Length; i++)
                {
                    acc += "/" + segments[i];
                    items.Add(new MacBreadcrumbItem(acc, segments[i], MacIconGlyph.None));
                }
            }
        }
        else
        {
            string trimmed = _currentDirectory.TrimEnd('\\', '/');
            string[] segments = trimmed.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            string acc = string.Empty;
            for (int i = 0; i < segments.Length; i++)
            {
                if (i == 0)
                {
                    acc = segments[0] + "\\";
                    items.Add(new MacBreadcrumbItem(acc, segments[0], MacIconGlyph.Folder));
                }
                else
                {
                    acc = acc.EndsWith("\\", StringComparison.Ordinal)
                        ? acc + segments[i]
                        : acc + "\\" + segments[i];
                    items.Add(new MacBreadcrumbItem(acc, segments[i], MacIconGlyph.None));
                }
            }
        }

        _breadcrumb.SetItems(items);
    }

    private void RefreshEntries()
    {
        _entries.Clear();
        if (!string.IsNullOrWhiteSpace(_currentDirectory))
        {
            IReadOnlyList<MacFileEntry> raw = _fileSystem.GetEntries(_currentDirectory);
            string query = (_searchQuery ?? string.Empty).Trim();

            for (int i = 0; i < raw.Count; i++)
            {
                MacFileEntry entry = raw[i];
                if (!MatchesSearch(entry, query))
                    continue;

                if (!entry.IsDirectory && !MatchesAllowedExtensions(entry.Name))
                    continue;

                _entries.Add(entry);
            }
        }

        SortEntries();

        // Keep selection consistent with filtered list
        if (_selectedEntry != null && FindEntryIndex(_selectedEntry) < 0)
        {
            _selectedEntry = null;
            _selectedEntries.Clear();
        }

        UpdateScrollMetrics();
        UpdateSelectedPathAndConfirmState();
        InvalidateVisual();
    }

    private bool MatchesSearch(MacFileEntry entry, string query)
    {
        if (query.Length == 0)
            return true;

        if (entry.Name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        if (!string.IsNullOrEmpty(entry.Kind) &&
            entry.Kind!.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        return false;
    }

    private bool MatchesAllowedExtensions(string fileName)
    {
        if (_allowedExtensions == null || _allowedExtensions.Count == 0)
            return true;

        string ext = Path.GetExtension(fileName ?? string.Empty);
        for (int i = 0; i < _allowedExtensions.Count; i++)
        {
            string allowed = (_allowedExtensions[i] ?? string.Empty).Trim();
            if (allowed.Length == 0 || string.Equals(allowed, "*", StringComparison.Ordinal) || string.Equals(allowed, ".*", StringComparison.Ordinal))
                return true;

            if (allowed[0] != '.')
                allowed = "." + allowed;

            if (string.Equals(ext, allowed, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private void SortEntries()
    {
        _entries.Sort((a, b) =>
        {
            // Folders always precede files in authentic macOS Finder sheets
            if (a.IsDirectory != b.IsDirectory)
                return a.IsDirectory ? -1 : 1;

            int cmp = _sortColumn switch
            {
                SortColumn.Kind => StringComparer.OrdinalIgnoreCase.Compare(
                    a.Kind ?? (a.IsDirectory ? "Folder" : "Document"),
                    b.Kind ?? (b.IsDirectory ? "Folder" : "Document")),
                SortColumn.Size => a.SizeBytes.CompareTo(b.SizeBytes),
                SortColumn.Modified => Nullable.Compare(a.ModifiedUtc, b.ModifiedUtc),
                _ => StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name)
            };

            if (cmp == 0)
                cmp = StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);

            return _sortAscending ? cmp : -cmp;
        });
    }

    private void SyncModeChrome()
    {
        _fileNameField.IsVisible = _mode == MacFileDialogMode.SaveFile;
        SyncLocalizedChrome();
    }

    private bool SyncLocalizedChrome()
    {
        bool buttonTextChanged = false;

        string searchPh = MacLocalization.Current.Get("fileDialog.searchPlaceholder", "Search");
        if (!string.Equals(_searchField.Placeholder, searchPh, StringComparison.Ordinal))
            _searchField.Placeholder = searchPh;

        string untitled = MacLocalization.Current.Get("fileDialog.untitled", "Untitled");
        if (!string.Equals(_fileNameField.Placeholder, untitled, StringComparison.Ordinal))
            _fileNameField.Placeholder = untitled;

        string cancelText = MacLocalization.Current.Get("fileDialog.cancel", "Cancel");
        if (!string.Equals(_cancelButton.Text, cancelText, StringComparison.Ordinal))
        {
            _cancelButton.Text = cancelText;
            buttonTextChanged = true;
        }

        string confirmText = ResolveConfirmButtonTitle();
        if (!string.Equals(_confirmButton.Text, confirmText, StringComparison.Ordinal))
        {
            _confirmButton.Text = confirmText;
            buttonTextChanged = true;
        }

        return buttonTextChanged;
    }

    private string ResolveConfirmButtonTitle() =>
        _mode switch
        {
            MacFileDialogMode.SaveFile => MacLocalization.Current.Get("fileDialog.save", "Save"),
            MacFileDialogMode.SelectFolder => MacLocalization.Current.Get("fileDialog.select", "Select"),
            _ => MacLocalization.Current.Get("fileDialog.open", "Open")
        };

    private void UpdateSelectedPathAndConfirmState()
    {
        switch (_mode)
        {
            case MacFileDialogMode.OpenFile:
                _selectedPath = _selectedEntry != null && !_selectedEntry.IsDirectory
                    ? _selectedEntry.FullPath
                    : null;
                _confirmButton.IsEnabled = _selectedEntry != null;
                break;

            case MacFileDialogMode.SelectFolder:
                _selectedPath = _selectedEntry != null && _selectedEntry.IsDirectory
                    ? _selectedEntry.FullPath
                    : string.IsNullOrWhiteSpace(_currentDirectory) ? null : _currentDirectory;
                _confirmButton.IsEnabled = !string.IsNullOrWhiteSpace(_selectedPath);
                break;

            case MacFileDialogMode.SaveFile:
            {
                string trimmed = (_fileName ?? string.Empty).Trim();
                _selectedPath = trimmed.Length > 0 && !string.IsNullOrWhiteSpace(_currentDirectory)
                    ? CombineDirectoryAndFile(_currentDirectory, trimmed)
                    : null;
                _confirmButton.IsEnabled = trimmed.Length > 0 || (_selectedEntry != null && _selectedEntry.IsDirectory);
                break;
            }
        }
    }

    private static string CombineDirectoryAndFile(string directory, string fileName)
    {
        if (string.IsNullOrWhiteSpace(directory))
            return fileName;

        bool useBackslash = directory.IndexOf('\\') >= 0;
        char sep = useBackslash ? '\\' : '/';
        if (directory[directory.Length - 1] == sep)
            return directory + fileName;

        return directory + sep + fileName;
    }

    private int FindEntryIndex(MacFileEntry target)
    {
        for (int i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].FullPath, target.FullPath, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private bool IsEntrySelected(MacFileEntry entry)
    {
        for (int i = 0; i < _selectedEntries.Count; i++)
        {
            if (string.Equals(_selectedEntries[i].FullPath, entry.FullPath, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private bool CanNavigateUp()
    {
        if (string.IsNullOrWhiteSpace(_currentDirectory))
            return false;

        string parent = _fileSystem.GetParentPath(_currentDirectory);
        return !string.IsNullOrWhiteSpace(parent) &&
               !string.Equals(parent, _currentDirectory, StringComparison.OrdinalIgnoreCase);
    }

    private void UpdateScrollMetrics()
    {
        float extentH = _entries.Count * RowHeight + 8f;
        float viewportH = _listViewportRect.Height;
        _maxScrollOffsetY = Math.Max(0f, extentH - viewportH);
        _scrollOffsetY = MathHelper.Clamp(_scrollOffsetY, 0f, _maxScrollOffsetY);

        _scrollBar.ViewportSize = viewportH;
        _scrollBar.ExtentSize = extentH;
        _scrollBar.Offset = _scrollOffsetY;
        _scrollBar.IsVisible = _scrollBar.CanScroll;
    }

    private void OnScrollBarOffsetChanged(float newOffset)
    {
        float clamped = MathHelper.Clamp(newOffset, 0f, _maxScrollOffsetY);
        if (MathHelper.Approximately(_scrollOffsetY, clamped))
            return;

        _scrollOffsetY = clamped;
        InvalidateVisual();
    }

    private void EnsureRowVisible(int rowIndex)
    {
        if (rowIndex < 0 || rowIndex >= _entries.Count || _listViewportRect.IsEmpty)
            return;

        float rowTop = 4f + rowIndex * RowHeight;
        float rowBottom = rowTop + RowHeight;
        if (rowTop < _scrollOffsetY)
        {
            _scrollOffsetY = MathHelper.Clamp(rowTop - 4f, 0f, _maxScrollOffsetY);
            _scrollBar.Offset = _scrollOffsetY;
        }
        else if (rowBottom > _scrollOffsetY + _listViewportRect.Height)
        {
            _scrollOffsetY = MathHelper.Clamp(rowBottom - _listViewportRect.Height + 4f, 0f, _maxScrollOffsetY);
            _scrollBar.Offset = _scrollOffsetY;
        }
    }

    private int HitTestFavorite(MacPoint point)
    {
        for (int i = 0; i < _favoriteRects.Count; i++)
        {
            if (_favoriteRects[i].Rect.Contains(point))
                return i;
        }

        return -1;
    }

    private int HitTestFileRow(MacPoint point)
    {
        if (!_listViewportRect.Contains(point))
            return -1;

        float localY = (point.Y - _listViewportRect.Y) + _scrollOffsetY - 4f;
        if (localY < 0f)
            return -1;

        int index = (int)(localY / RowHeight);
        return index >= 0 && index < _entries.Count ? index : -1;
    }

    private SortColumn? HitTestColumnHeader(MacPoint point)
    {
        if (!_columnHeaderRect.Contains(point))
            return null;

        float x = point.X - _columnHeaderRect.X;
        if (x <= _colNameW) return SortColumn.Name;
        if (x <= _colNameW + _colKindW) return SortColumn.Kind;
        if (x <= _colNameW + _colKindW + _colSizeW) return SortColumn.Size;
        return SortColumn.Modified;
    }

    protected override MacElement? HitTestCore(MacPoint localPoint)
    {
        if (!IsVisible || !IsHitTestVisible || Bounds.IsEmpty || !Bounds.Contains(localPoint))
            return null;

        // Interactive child controls take hit-test priority
        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
        {
            MacElement? barHit = _scrollBar.HitTest(localPoint);
            if (barHit != null) return barHit;
        }

        MacElement? childHit = _backButton.HitTest(localPoint)
                               ?? _breadcrumb.HitTest(localPoint)
                               ?? _searchField.HitTest(localPoint)
                               ?? (_fileNameField.IsVisible ? _fileNameField.HitTest(localPoint) : null)
                               ?? _cancelButton.HitTest(localPoint)
                               ?? _confirmButton.HitTest(localPoint);
        if (childHit != null)
            return childHit;

        return this;
    }

    public override void OnPointerMoved(MacPointerEventArgs e)
    {
        bool upHover = CanNavigateUp() && !_upButtonRect.IsEmpty && _upButtonRect.Contains(e.Position);
        int favHover = HitTestFavorite(e.Position);
        int rowHover = HitTestFileRow(e.Position);
        bool colHover = HitTestColumnHeader(e.Position).HasValue;

        Cursor = (upHover || favHover >= 0 || rowHover >= 0 || colHover)
            ? MacCursorType.Hand
            : MacCursorType.Arrow;

        if (_isUpHovered != upHover || _hoveredFavoriteIndex != favHover || _hoveredRowIndex != rowHover)
        {
            _isUpHovered = upHover;
            _hoveredFavoriteIndex = favHover;
            _hoveredRowIndex = rowHover;
            InvalidateVisual();
        }
    }

    public override void OnPointerExited(MacPointerEventArgs e)
    {
        Cursor = MacCursorType.Arrow;
        if (_isUpHovered || _isUpPressed || _hoveredFavoriteIndex != -1 || _pressedFavoriteIndex != -1 || _hoveredRowIndex != -1)
        {
            _isUpHovered = false;
            _isUpPressed = false;
            _hoveredFavoriteIndex = -1;
            _pressedFavoriteIndex = -1;
            _hoveredRowIndex = -1;
            InvalidateVisual();
        }
    }

    public override void OnPointerPressed(MacPointerEventArgs e)
    {
        if (e.Button != MacPointerButton.Left || !IsEnabled)
            return;

        if (CanNavigateUp() && !_upButtonRect.IsEmpty && _upButtonRect.Contains(e.Position))
        {
            _isUpPressed = true;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        int favIdx = HitTestFavorite(e.Position);
        if (favIdx >= 0)
        {
            _pressedFavoriteIndex = favIdx;
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        SortColumn? col = HitTestColumnHeader(e.Position);
        if (col.HasValue)
        {
            if (_sortColumn == col.Value)
                _sortAscending = !_sortAscending;
            else
            {
                _sortColumn = col.Value;
                _sortAscending = true;
            }
            SortEntries();
            e.Handled = true;
            InvalidateVisual();
            return;
        }

        int rowIdx = HitTestFileRow(e.Position);
        if (rowIdx >= 0)
        {
            MacFileEntry entry = _entries[rowIdx];
            HandleRowPointerPress(rowIdx, entry, e);
            e.Handled = true;
            return;
        }

        if (_listViewportRect.Contains(e.Position))
        {
            SelectEntry(null);
            e.Handled = true;
        }
    }

    private void HandleRowPointerPress(int rowIdx, MacFileEntry entry, MacPointerEventArgs e)
    {
        bool shift = (e.Modifiers & MacKeyModifiers.Shift) != 0;
        bool multiMod = (e.Modifiers & (MacKeyModifiers.Control | MacKeyModifiers.Meta)) != 0;

        if (_allowMultiSelect && shift && _anchorSelectIndex >= 0 && _anchorSelectIndex < _entries.Count)
        {
            _selectedEntries.Clear();
            int start = Math.Min(_anchorSelectIndex, rowIdx);
            int end = Math.Max(_anchorSelectIndex, rowIdx);
            for (int i = start; i <= end; i++)
                _selectedEntries.Add(_entries[i]);
            _selectedEntry = entry;
            UpdateSelectedPathAndConfirmState();
            InvalidateVisual();
        }
        else if (_allowMultiSelect && multiMod)
        {
            int existing = -1;
            for (int i = 0; i < _selectedEntries.Count; i++)
            {
                if (string.Equals(_selectedEntries[i].FullPath, entry.FullPath, StringComparison.OrdinalIgnoreCase))
                {
                    existing = i;
                    break;
                }
            }

            if (existing >= 0)
            {
                _selectedEntries.RemoveAt(existing);
                _selectedEntry = _selectedEntries.Count > 0 ? _selectedEntries[_selectedEntries.Count - 1] : null;
            }
            else
            {
                _selectedEntries.Add(entry);
                _selectedEntry = entry;
                _anchorSelectIndex = rowIdx;
            }

            UpdateSelectedPathAndConfirmState();
            InvalidateVisual();
        }
        else
        {
            SelectEntry(entry);
        }

        if (e.ClickCount >= 2)
        {
            if (entry.IsDirectory)
            {
                NavigateTo(entry.FullPath);
            }
            else if (_mode == MacFileDialogMode.OpenFile || _mode == MacFileDialogMode.SaveFile)
            {
                Confirm();
            }
        }
    }

    public override void OnPointerReleased(MacPointerEventArgs e)
    {
        if (_isUpPressed)
        {
            _isUpPressed = false;
            e.Handled = true;
            InvalidateVisual();
            if (CanNavigateUp() && _upButtonRect.Contains(e.Position))
            {
                NavigateUp();
            }
            return;
        }

        if (_pressedFavoriteIndex >= 0)
        {
            int pressed = _pressedFavoriteIndex;
            _pressedFavoriteIndex = -1;
            e.Handled = true;
            InvalidateVisual();
            if (HitTestFavorite(e.Position) == pressed && pressed < _favoriteRects.Count)
            {
                NavigateTo(_favoriteRects[pressed].Path);
            }
        }
    }

    public override void OnPointerCaptureLost()
    {
        base.OnPointerCaptureLost();
        bool changed = _isUpPressed ||
                       _isUpHovered ||
                       _pressedFavoriteIndex != -1 ||
                       _hoveredFavoriteIndex != -1 ||
                       _hoveredRowIndex != -1;

        _isUpPressed = false;
        _isUpHovered = false;
        _pressedFavoriteIndex = -1;
        _hoveredFavoriteIndex = -1;
        _hoveredRowIndex = -1;
        Cursor = MacCursorType.Arrow;

        if (changed)
            InvalidateVisual();
    }

    public override void OnScrollWheel(MacScrollEventArgs e)
    {
        if (!IsEnabled || _maxScrollOffsetY <= 0.5f || !_listViewportRect.Contains(e.Position))
            return;

        float step = RowHeight * 2.5f;
        float next = MathHelper.Clamp(_scrollOffsetY - e.DeltaY * step, 0f, _maxScrollOffsetY);
        if (!MathHelper.Approximately(_scrollOffsetY, next))
        {
            _scrollOffsetY = next;
            _scrollBar.Offset = _scrollOffsetY;
            _scrollBar.WakeOverlay();
            InvalidateVisual();
            e.Handled = true;
        }
    }

    public override void OnKeyDown(MacKeyEventArgs e)
    {
        if (!IsEnabled)
            return;

        switch (e.Key)
        {
            case MacKey.Down:
                if (_entries.Count > 0)
                {
                    int current = _selectedEntry != null ? FindEntryIndex(_selectedEntry) : -1;
                    int next = current < 0 ? 0 : Math.Min(_entries.Count - 1, current + 1);
                    SelectEntry(_entries[next]);
                    EnsureRowVisible(next);
                    e.Handled = true;
                }
                break;

            case MacKey.Up:
                if (_entries.Count > 0)
                {
                    int current = _selectedEntry != null ? FindEntryIndex(_selectedEntry) : _entries.Count;
                    int next = current <= 0 ? 0 : current - 1;
                    SelectEntry(_entries[next]);
                    EnsureRowVisible(next);
                    e.Handled = true;
                }
                break;

            case MacKey.Enter:
                Confirm();
                e.Handled = true;
                break;

            case MacKey.Backspace:
                if (NavigateUp())
                    e.Handled = true;
                break;

            case MacKey.Escape:
                Cancel();
                e.Handled = true;
                break;
        }
    }

    protected override MacSize MeasureOverride(MacSize availableSize)
    {
        SyncLocalizedChrome();
        float w = float.IsInfinity(availableSize.Width) ? 760f : Math.Max(420f, availableSize.Width);
        float h = float.IsInfinity(availableSize.Height) ? 500f : Math.Max(320f, availableSize.Height);

        _backButton.Measure(new MacSize(36f, 28f));
        _searchField.Measure(new MacSize(180f, 26f));
        _breadcrumb.Measure(new MacSize(Math.Max(120f, w - 280f), 28f));
        _fileNameField.Measure(new MacSize(Math.Max(160f, w - 120f), 28f));
        _cancelButton.Measure(new MacSize(100f, 28f));
        _confirmButton.Measure(new MacSize(100f, 28f));
        _scrollBar.Measure(new MacSize(10f, Math.Max(60f, h - ToolbarHeight - OpenFooterHeight)));

        return new MacSize(w, h);
    }

    public override void InvalidateMeasure()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateMeasure();
    }

    public override void InvalidateArrange()
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateArrange();
    }

    public override void InvalidateVisual(MacRect? dirtyBounds)
    {
        if (_suppressChildLayoutInvalidation)
            return;
        base.InvalidateVisual(dirtyBounds);
    }

    protected override void ArrangeOverride(MacRect bounds)
    {
        _suppressChildLayoutInvalidation = true;
        try
        {
            SyncLocalizedChrome();
            MacRect inner = bounds.Deflate(Padding);
            if (inner.IsEmpty)
                return;

            float footerH = _mode == MacFileDialogMode.SaveFile ? SaveFooterHeight : OpenFooterHeight;
            _toolbarRect = new MacRect(inner.X, inner.Y, inner.Width, Math.Min(ToolbarHeight, inner.Height));
            _footerRect = new MacRect(inner.X, Math.Max(_toolbarRect.Bottom, inner.Bottom - footerH), inner.Width, Math.Min(footerH, Math.Max(0f, inner.Bottom - _toolbarRect.Bottom)));

            // Arrange top toolbar: Back + Up + Breadcrumb + SearchField
            float toolCenterY = _toolbarRect.CenterY;
            float btnSize = 26f;
            float cursorX = _toolbarRect.X + 12f;

            MacRect backRect = new(cursorX, toolCenterY - btnSize * 0.5f, btnSize, btnSize);
            if (_backButton.IsVisible && _backButton.IsMeasureDirty)
                _backButton.Measure(backRect.Size);
            _backButton.Arrange(backRect);
            cursorX += btnSize + 6f;

            _upButtonRect = new MacRect(cursorX, toolCenterY - btnSize * 0.5f, btnSize, btnSize);
            cursorX += btnSize + 10f;

            float searchW = MathHelper.Clamp(_toolbarRect.Width * 0.25f, 120f, 196f);
            float searchH = 24f;
            MacRect searchRect = new(_toolbarRect.Right - 12f - searchW, toolCenterY - searchH * 0.5f, searchW, searchH);
            if (_searchField.IsVisible && _searchField.IsMeasureDirty)
                _searchField.Measure(searchRect.Size);
            _searchField.Arrange(searchRect);

            float crumbW = Math.Max(60f, searchRect.Left - 10f - cursorX);
            float crumbH = 28f;
            MacRect crumbRect = new(cursorX, toolCenterY - crumbH * 0.5f, crumbW, crumbH);
            if (_breadcrumb.IsVisible && _breadcrumb.IsMeasureDirty)
                _breadcrumb.Measure(crumbRect.Size);
            _breadcrumb.Arrange(crumbRect);

            // Body split: Frosted Favorites sidebar + Finder file list
            float bodyTop = _toolbarRect.Bottom + 1f;
            float bodyH = Math.Max(0f, _footerRect.Top - 1f - bodyTop);
            float sideW = Math.Min(SidebarWidth, inner.Width * 0.34f);

            _sidebarRect = new MacRect(inner.X, bodyTop, sideW, bodyH);
            _listPaneRect = new MacRect(_sidebarRect.Right + 1f, bodyTop, Math.Max(0f, inner.Right - (_sidebarRect.Right + 1f)), bodyH);

            // Compute favorite sidebar item rects
            _favoriteRects.Clear();
            IReadOnlyList<(string Name, string Path, MacIconGlyph Icon)> favs = _fileSystem.GetFavoriteLocations();
            float favY = _sidebarRect.Top + 32f;
            for (int i = 0; i < favs.Count; i++)
            {
                if (favY + FavoriteRowHeight > _sidebarRect.Bottom - 6f)
                    break;

                MacRect rect = new(_sidebarRect.X + 8f, favY, Math.Max(0f, _sidebarRect.Width - 16f), FavoriteRowHeight);
                _favoriteRects.Add((favs[i].Name, favs[i].Path, favs[i].Icon, rect));
                favY += FavoriteRowHeight + 2f;
            }

            // File list column header + viewport
            float colH = Math.Min(ColumnHeaderHeight, _listPaneRect.Height);
            _columnHeaderRect = new MacRect(_listPaneRect.X, _listPaneRect.Y, _listPaneRect.Width, colH);
            _listViewportRect = new MacRect(
                _listPaneRect.X,
                _columnHeaderRect.Bottom + 1f,
                _listPaneRect.Width,
                Math.Max(0f, _listPaneRect.Bottom - (_columnHeaderRect.Bottom + 1f)));

            ComputeColumnWidths(_listPaneRect.Width);
            UpdateScrollMetrics();

            MacRect barRect = new(
                _listViewportRect.Right - 11f,
                _listViewportRect.Top + 2f,
                10f,
                Math.Max(0f, _listViewportRect.Height - 4f));
            if (_scrollBar.IsVisible && _scrollBar.IsMeasureDirty)
                _scrollBar.Measure(barRect.Size);
            _scrollBar.Arrange(barRect);

            // Arrange footer: Save As filename row (in SaveFile mode) + Cancel / Primary buttons
            if (_mode == MacFileDialogMode.SaveFile)
            {
                float saveRowY = _footerRect.Top + 10f;
                float labelW = 68f;
                _saveLabelRect = new MacRect(_footerRect.X + 16f, saveRowY, labelW, 28f);
                float fieldX = _saveLabelRect.Right + 8f;
                float fieldW = Math.Max(100f, _footerRect.Right - 16f - fieldX);
                MacRect fieldRect = new(fieldX, saveRowY, fieldW, 28f);
                if (_fileNameField.IsVisible && _fileNameField.IsMeasureDirty)
                    _fileNameField.Measure(fieldRect.Size);
                _fileNameField.Arrange(fieldRect);
            }
            else
            {
                _saveLabelRect = MacRect.Empty;
            }

            float actionRowY = _footerRect.Bottom - 12f - 28f;
            if (_confirmButton.IsVisible && _confirmButton.IsMeasureDirty)
                _confirmButton.Measure(new MacSize(120f, 28f));
            if (_cancelButton.IsVisible && _cancelButton.IsMeasureDirty)
                _cancelButton.Measure(new MacSize(120f, 28f));
            float confirmW = Math.Max(82f, _confirmButton.DesiredSize.Width);
            float cancelW = Math.Max(80f, _cancelButton.DesiredSize.Width);

            _confirmButton.Arrange(new MacRect(_footerRect.Right - 14f - confirmW, actionRowY, confirmW, 28f));
            _cancelButton.Arrange(new MacRect(_confirmButton.Bounds.Left - 10f - cancelW, actionRowY, cancelW, 28f));
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }
    }

    private void ComputeColumnWidths(float listWidth)
    {
        float usable = Math.Max(120f, listWidth - 14f);
        _colKindW = MathHelper.Clamp(usable * 0.21f, 76f, 130f);
        _colSizeW = MathHelper.Clamp(usable * 0.14f, 56f, 92f);
        _colDateW = MathHelper.Clamp(usable * 0.21f, 84f, 136f);
        _colNameW = Math.Max(110f, usable - _colKindW - _colSizeW - _colDateW);
    }

    protected override void OnRender(IMacCanvas canvas)
    {
        if (Bounds.IsEmpty)
            return;

        _suppressChildLayoutInvalidation = true;
        try
        {
            if (SyncLocalizedChrome() && !_footerRect.IsEmpty)
            {
                _cancelButton.Measure(new MacSize(120f, 28f));
                _confirmButton.Measure(new MacSize(120f, 28f));
                float actionRowY = _footerRect.Bottom - 12f - 28f;
                float confirmW = Math.Max(82f, _confirmButton.DesiredSize.Width);
                float cancelW = Math.Max(80f, _cancelButton.DesiredSize.Width);
                _confirmButton.Arrange(new MacRect(_footerRect.Right - 14f - confirmW, actionRowY, confirmW, 28f));
                _cancelButton.Arrange(new MacRect(_confirmButton.Bounds.Left - 10f - cancelW, actionRowY, cancelW, 28f));
            }
        }
        finally
        {
            _suppressChildLayoutInvalidation = false;
        }

        MacTheme theme = EffectiveTheme;
        float outerRadius = theme.IsLiquidGlass ? 16f : 12f;
        MacCornerRadius outerCorner = new(outerRadius);

        // Sheet elevation shadow & outer container shell
        canvas.DrawShadow(Bounds, outerCorner, theme.CardShadow, squircle: true);

        MacColor sheetBg = theme.IsDark ? MacColor.FromHex("#1E1E20") : MacColor.White;
        canvas.DrawRoundRect(
            Bounds,
            outerCorner,
            new MacSolidBrush(ApplyElementOpacity(sheetBg)),
            stroke: ApplyElementOpacity(theme.IsDark ? MacColor.FromRgba(255, 255, 255, 0.14) : theme.BorderMid),
            strokeWidth: 1f,
            squircle: true);

        canvas.Save();
        try
        {
            canvas.ClipRoundRect(Bounds, outerCorner, squircle: true);

            RenderToolbar(canvas, theme);
            RenderSidebar(canvas, theme);
            RenderFileList(canvas, theme);
            RenderFooter(canvas, theme);
        }
        finally
        {
            canvas.Restore();
        }
    }

    protected override void RenderChildren(IMacCanvas canvas)
    {
        _backButton.Render(canvas);
        _breadcrumb.Render(canvas);
        _searchField.Render(canvas);

        if (_scrollBar.IsVisible && _scrollBar.CanScroll)
            _scrollBar.Render(canvas);

        if (_fileNameField.IsVisible)
            _fileNameField.Render(canvas);

        _cancelButton.Render(canvas);
        _confirmButton.Render(canvas);
    }

    private void RenderToolbar(IMacCanvas canvas, MacTheme theme)
    {
        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(_toolbarRect, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);
        }
        else
        {
            canvas.DrawRect(_toolbarRect, new MacSolidBrush(ApplyElementOpacity(theme.TitleBarBackground)));
        }

        // Top subtle specular highlight
        canvas.DrawLine(
            new MacPoint(_toolbarRect.Left, _toolbarRect.Top + 0.5f),
            new MacPoint(_toolbarRect.Right, _toolbarRect.Top + 0.5f),
            ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, theme.IsDark ? 0.12 : 0.75)),
            1f,
            roundCap: false);

        // Bottom hairline divider
        canvas.DrawLine(
            new MacPoint(_toolbarRect.Left, _toolbarRect.Bottom + 0.5f),
            new MacPoint(_toolbarRect.Right, _toolbarRect.Bottom + 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        // Parent / Up directory button
        if (!_upButtonRect.IsEmpty)
        {
            bool canUp = CanNavigateUp();
            float upR = theme.IsLiquidGlass ? _upButtonRect.Height * 0.5f : 5.5f;
            MacCornerRadius upCorner = new(upR);
            MacButtonVariant bgVariant = theme.IsLiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary;
            MacButtonChrome.DrawButtonSurface(
                canvas,
                _upButtonRect,
                upCorner,
                theme,
                bgVariant,
                canUp && _isUpHovered,
                canUp && _isUpPressed,
                c => ApplyElementOpacity(canUp ? c : c.MultiplyOpacity(0.45)),
                squircle: !theme.IsLiquidGlass);

            MacColor chevronColor = canUp ? theme.LabelColor : theme.TertiaryLabelColor;
            MacRect chevronRect = _upButtonRect.Deflate(6f);
            MacButtonChrome.DrawChevron(canvas, chevronRect, MacChevronDirection.Up, ApplyElementOpacity(chevronColor), 1.65f);
        }
    }

    private void RenderSidebar(IMacCanvas canvas, MacTheme theme)
    {
        if (_sidebarRect.IsEmpty)
            return;

        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(_sidebarRect, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);
        }
        else
        {
            canvas.DrawRect(_sidebarRect, new MacSolidBrush(ApplyElementOpacity(theme.SidebarBackground)));
        }

        // Right hairline separator
        canvas.DrawLine(
            new MacPoint(_sidebarRect.Right + 0.5f, _sidebarRect.Top),
            new MacPoint(_sidebarRect.Right + 0.5f, _sidebarRect.Bottom),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        // "Favorites" section label
        MacTextStyle sectionStyle = theme.Typography.Subheadline with
        {
            FontSize = 11f,
            Weight = MacFontWeight.SemiBold,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center
        };
        canvas.DrawText(
            MacLocalization.Current.Get("fileDialog.favorites", "Favorites"),
            new MacRect(_sidebarRect.X + 14f, _sidebarRect.Top + 8f, Math.Max(0f, _sidebarRect.Width - 24f), 20f),
            sectionStyle);

        float rowRadius = theme.IsLiquidGlass ? 8.5f : 6.5f;
        for (int i = 0; i < _favoriteRects.Count; i++)
        {
            (string name, string path, MacIconGlyph icon, MacRect rect) = _favoriteRects[i];
            bool isActive = string.Equals(path, _currentDirectory, StringComparison.OrdinalIgnoreCase);
            bool isHovered = i == _hoveredFavoriteIndex;
            bool isPressed = i == _pressedFavoriteIndex;

            if (isActive)
            {
                if (theme.IsLiquidGlass)
                {
                    MacColor glassPill = theme.IsDark
                        ? MacColor.AlphaBlend(theme.AccentColor.WithOpacity(0.28), MacColor.FromRgba(255, 255, 255, 0.10))
                        : MacColor.AlphaBlend(theme.AccentColor.WithOpacity(0.18), MacColor.FromRgba(255, 255, 255, 0.72));
                    MacColor rim = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.22)
                        : MacColor.FromRgba(255, 255, 255, 0.88);
                    canvas.DrawRoundRect(
                        rect,
                        new MacCornerRadius(rowRadius),
                        new MacSolidBrush(ApplyElementOpacity(glassPill)),
                        stroke: ApplyElementOpacity(rim),
                        strokeWidth: 0.9f,
                        squircle: true);
                }
                else
                {
                    canvas.DrawRoundRect(
                        rect,
                        new MacCornerRadius(rowRadius),
                        new MacSolidBrush(ApplyElementOpacity(theme.AccentSelection)),
                        squircle: true);
                }
            }
            else if (isHovered || isPressed)
            {
                MacColor hoverBg = theme.IsDark
                    ? MacColor.FromRgba(255, 255, 255, isPressed ? 0.11 : 0.06)
                    : MacColor.FromRgba(0, 0, 0, isPressed ? 0.09 : 0.045);
                canvas.DrawRoundRect(rect, new MacCornerRadius(rowRadius), new MacSolidBrush(ApplyElementOpacity(hoverBg)), squircle: true);
            }

            bool solidAccent = isActive && !theme.IsLiquidGlass;
            MacColor iconColor = solidAccent ? theme.AccentForegroundColor : theme.AccentColor;
            MacColor textColor = solidAccent ? theme.AccentForegroundColor : theme.LabelColor;

            MacRect iconRect = new(rect.X + 9f, rect.Y + (rect.Height - 15f) * 0.5f, 15f, 15f);
            MacGlyphPaths.DrawGlyph(canvas, icon, iconRect, ApplyElementOpacity(iconColor), 1.6f);

            MacTextStyle itemStyle = theme.Typography.Body with
            {
                FontSize = 12.8f,
                Weight = isActive ? MacFontWeight.SemiBold : MacFontWeight.Regular,
                Color = ApplyElementOpacity(textColor),
                Alignment = MacTextAlignment.Start,
                VerticalAlignment = MacVerticalAlignment.Center,
                Trimming = MacTextTrimming.CharacterEllipsis
            };
            canvas.DrawText(
                name,
                new MacRect(iconRect.Right + 8f, rect.Y, Math.Max(0f, rect.Right - iconRect.Right - 14f), rect.Height),
                itemStyle);
        }
    }

    private void RenderFileList(IMacCanvas canvas, MacTheme theme)
    {
        if (_listPaneRect.IsEmpty)
            return;

        // Column header strip
        MacColor headerBg = theme.IsDark ? MacColor.FromHex("#252527") : MacColor.FromHex("#F7F7F9");
        canvas.DrawRect(_columnHeaderRect, new MacSolidBrush(ApplyElementOpacity(headerBg)));

        DrawColumnHeader(canvas, theme, MacLocalization.Current.Get("fileDialog.name", "Name"), _columnHeaderRect.X, _colNameW, MacTextAlignment.Start, SortColumn.Name);
        DrawColumnHeader(canvas, theme, MacLocalization.Current.Get("fileDialog.kind", "Kind"), _columnHeaderRect.X + _colNameW, _colKindW, MacTextAlignment.Start, SortColumn.Kind);
        DrawColumnHeader(canvas, theme, MacLocalization.Current.Get("fileDialog.size", "Size"), _columnHeaderRect.X + _colNameW + _colKindW, _colSizeW, MacTextAlignment.End, SortColumn.Size);
        DrawColumnHeader(canvas, theme, MacLocalization.Current.Get("fileDialog.dateModified", "Date Modified"), _columnHeaderRect.X + _colNameW + _colKindW + _colSizeW, _colDateW, MacTextAlignment.End, SortColumn.Modified);

        canvas.DrawLine(
            new MacPoint(_columnHeaderRect.Left, _columnHeaderRect.Bottom + 0.5f),
            new MacPoint(_columnHeaderRect.Right, _columnHeaderRect.Bottom + 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        // Scrollable file list viewport
        if (_listViewportRect.IsEmpty)
            return;

        canvas.Save();
        try
        {
            canvas.ClipRect(_listViewportRect);

            if (_entries.Count == 0)
            {
                string emptyMsg = string.IsNullOrWhiteSpace(_searchQuery)
                    ? MacLocalization.Current.Get("fileDialog.emptyFolder", "This folder is empty")
                    : MacLocalization.Current.Get("fileDialog.noMatchingFiles", "No matching files found");
                MacTextStyle emptyStyle = theme.Typography.Body with
                {
                    FontSize = 13f,
                    Color = ApplyElementOpacity(theme.TertiaryLabelColor),
                    Alignment = MacTextAlignment.Center,
                    VerticalAlignment = MacVerticalAlignment.Center
                };
                canvas.DrawText(emptyMsg, _listViewportRect, emptyStyle);
                return;
            }

            float rowRadius = theme.IsLiquidGlass ? 7f : 6f;
            int firstVisible = Math.Max(0, (int)Math.Floor((_scrollOffsetY - 4f) / RowHeight));
            float viewportBottom = _listViewportRect.Bottom;

            for (int i = firstVisible; i < _entries.Count; i++)
            {
                float rowY = _listViewportRect.Top + 4f + i * RowHeight - _scrollOffsetY;
                if (rowY > viewportBottom)
                    break;
                if (rowY + RowHeight < _listViewportRect.Top)
                    continue;

                MacFileEntry entry = _entries[i];
                MacRect rowRect = new(_listViewportRect.X + 6f, rowY, Math.Max(0f, _listViewportRect.Width - 18f), RowHeight);
                bool selected = IsEntrySelected(entry);
                bool hovered = i == _hoveredRowIndex;
                bool dimmedFile = _mode == MacFileDialogMode.SelectFolder && !entry.IsDirectory;

                if (selected)
                {
                    MacBrush selBrush = MacLinearGradientBrush.Vertical(
                        ApplyElementOpacity(theme.AccentLight),
                        ApplyElementOpacity(theme.AccentColor));
                    canvas.DrawRoundRect(rowRect, new MacCornerRadius(rowRadius), selBrush, squircle: true);
                }
                else if (hovered)
                {
                    MacColor hoverBg = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.06)
                        : MacColor.FromRgba(0, 0, 0, 0.045);
                    canvas.DrawRoundRect(rowRect, new MacCornerRadius(rowRadius), new MacSolidBrush(ApplyElementOpacity(hoverBg)), squircle: true);
                }
                else if (i % 2 == 1)
                {
                    MacColor stripeBg = theme.IsDark
                        ? MacColor.FromRgba(255, 255, 255, 0.025)
                        : MacColor.FromRgba(0, 0, 0, 0.022);
                    canvas.DrawRoundRect(rowRect, new MacCornerRadius(rowRadius), new MacSolidBrush(ApplyElementOpacity(stripeBg)), squircle: true);
                }

                float colX = _listPaneRect.X;
                float iconSize = 16f;
                MacRect iconRect = new(colX + 14f, rowRect.Y + (rowRect.Height - iconSize) * 0.5f, iconSize, iconSize);
                if (entry.IsDirectory)
                {
                    DrawFinderFolderIcon(canvas, iconRect, theme, selected);
                }
                else
                {
                    DrawFinderDocumentIcon(canvas, iconRect, theme, selected, dimmedFile);
                }

                MacColor primaryFg = selected
                    ? MacColor.White
                    : dimmedFile
                        ? theme.TertiaryLabelColor
                        : theme.LabelColor;
                MacColor secondaryFg = selected
                    ? MacColor.FromRgba(255, 255, 255, 0.84)
                    : dimmedFile
                        ? theme.TertiaryLabelColor
                        : theme.SecondaryLabelColor;

                MacTextStyle nameStyle = theme.Typography.Body with
                {
                    FontSize = 12.6f,
                    Weight = selected ? MacFontWeight.Medium : MacFontWeight.Regular,
                    Color = ApplyElementOpacity(primaryFg),
                    Alignment = MacTextAlignment.Start,
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                MacTextStyle metaStyle = theme.Typography.Subheadline with
                {
                    FontSize = 11.5f,
                    Color = ApplyElementOpacity(secondaryFg),
                    VerticalAlignment = MacVerticalAlignment.Center,
                    Trimming = MacTextTrimming.CharacterEllipsis
                };

                float nameLeft = iconRect.Right + 8f;
                float nameW = Math.Max(0f, (colX + _colNameW) - nameLeft - 6f);
                canvas.DrawText(entry.Name, new MacRect(nameLeft, rowRect.Y, nameW, rowRect.Height), nameStyle);

                string kindText = entry.IsDirectory
                    ? (string.IsNullOrEmpty(entry.Kind) || string.Equals(entry.Kind, "Folder", StringComparison.Ordinal)
                        ? MacLocalization.Current.Get("fileDialog.folder", "Folder")
                        : entry.Kind!)
                    : (entry.Kind ?? LocalFileSystemProvider.DescribeFileKind(entry.Name));
                canvas.DrawText(
                    kindText,
                    new MacRect(colX + _colNameW + 4f, rowRect.Y, Math.Max(0f, _colKindW - 8f), rowRect.Height),
                    metaStyle with { Alignment = MacTextAlignment.Start });

                string sizeText = entry.IsDirectory ? "--" : FormatFileSize(entry.SizeBytes);
                canvas.DrawText(
                    sizeText,
                    new MacRect(colX + _colNameW + _colKindW + 4f, rowRect.Y, Math.Max(0f, _colSizeW - 10f), rowRect.Height),
                    metaStyle with { Alignment = MacTextAlignment.End });

                string dateText = FormatModifiedDate(entry.ModifiedUtc);
                canvas.DrawText(
                    dateText,
                    new MacRect(colX + _colNameW + _colKindW + _colSizeW + 4f, rowRect.Y, Math.Max(0f, _colDateW - 14f), rowRect.Height),
                    metaStyle with { Alignment = MacTextAlignment.End });
            }
        }
        finally
        {
            canvas.Restore();
        }
    }

    private void DrawColumnHeader(
        IMacCanvas canvas,
        MacTheme theme,
        string title,
        float x,
        float width,
        MacTextAlignment alignment,
        SortColumn column)
    {
        if (width <= 12f)
            return;

        bool isSorted = _sortColumn == column;
        MacTextStyle style = theme.Typography.Subheadline with
        {
            FontSize = 11f,
            Weight = isSorted ? MacFontWeight.SemiBold : MacFontWeight.Medium,
            Color = ApplyElementOpacity(isSorted ? theme.LabelColor : theme.SecondaryLabelColor),
            Alignment = alignment,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        float padLeft = column == SortColumn.Name ? 14f : 6f;
        float padRight = isSorted ? 18f : 10f;
        canvas.DrawText(
            title,
            new MacRect(x + padLeft, _columnHeaderRect.Y, Math.Max(0f, width - padLeft - padRight), _columnHeaderRect.Height),
            style);

        if (isSorted)
        {
            MacRect chevronRect = new(x + width - 16f, _columnHeaderRect.CenterY - 5f, 10f, 10f);
            MacButtonChrome.DrawChevron(
                canvas,
                chevronRect,
                _sortAscending ? MacChevronDirection.Up : MacChevronDirection.Down,
                ApplyElementOpacity(theme.SecondaryLabelColor),
                1.35f);
        }

        // Subtle column divider
        if (column != SortColumn.Modified)
        {
            canvas.DrawLine(
                new MacPoint(x + width - 0.5f, _columnHeaderRect.Top + 6f),
                new MacPoint(x + width - 0.5f, _columnHeaderRect.Bottom - 6f),
                ApplyElementOpacity(theme.SeparatorColor),
                1f,
                roundCap: false);
        }
    }

    private void RenderFooter(IMacCanvas canvas, MacTheme theme)
    {
        if (_footerRect.IsEmpty)
            return;

        if (theme.IsLiquidGlass)
        {
            canvas.DrawBackdropBlur(_footerRect, MacCornerRadius.Zero, theme.SidebarGlass, squircle: false);
        }
        else
        {
            canvas.DrawRect(_footerRect, new MacSolidBrush(ApplyElementOpacity(theme.TitleBarBackground)));
        }

        canvas.DrawLine(
            new MacPoint(_footerRect.Left, _footerRect.Top + 0.5f),
            new MacPoint(_footerRect.Right, _footerRect.Top + 0.5f),
            ApplyElementOpacity(theme.SeparatorColor),
            1f,
            roundCap: false);

        if (_mode == MacFileDialogMode.SaveFile && !_saveLabelRect.IsEmpty)
        {
            MacTextStyle saveLabelStyle = theme.Typography.Body with
            {
                FontSize = 12.8f,
                Weight = MacFontWeight.Medium,
                Color = ApplyElementOpacity(theme.LabelColor),
                Alignment = MacTextAlignment.End,
                VerticalAlignment = MacVerticalAlignment.Center
            };
            canvas.DrawText(MacLocalization.Current.Get("fileDialog.saveAs", "Save As:"), _saveLabelRect, saveLabelStyle);
        }

        // Left-side Finder item count / extension filter status summary
        string statusText = BuildFooterStatusText();
        MacTextStyle statusStyle = theme.Typography.Subheadline with
        {
            FontSize = 11.5f,
            Color = ApplyElementOpacity(theme.SecondaryLabelColor),
            Alignment = MacTextAlignment.Start,
            VerticalAlignment = MacVerticalAlignment.Center,
            Trimming = MacTextTrimming.CharacterEllipsis
        };

        float actionRowY = _footerRect.Bottom - 12f - 28f;
        float statusW = Math.Max(0f, _cancelButton.Bounds.Left - 14f - (_footerRect.X + 16f));
        if (statusW > 20f)
        {
            canvas.DrawText(statusText, new MacRect(_footerRect.X + 16f, actionRowY, statusW, 28f), statusStyle);
        }
    }

    private string BuildFooterStatusText()
    {
        string countLabel = _entries.Count == 1
            ? MacLocalization.Current.Get("fileDialog.itemSingular", "1 item")
            : MacLocalization.Current.Format("fileDialog.itemPluralFormat", _entries.Count);
        if (_selectedEntries.Count > 1)
        {
            countLabel += MacLocalization.Current.Format("fileDialog.selectedCountFormat", _selectedEntries.Count);
        }

        if (_allowedExtensions.Count > 0)
        {
            string extList = string.Join(", ", _allowedExtensions);
            return countLabel + "  \u2022  " + extList;
        }

        return countLabel;
    }

    private void DrawFinderFolderIcon(IMacCanvas canvas, MacRect rect, MacTheme theme, bool selected)
    {
        float x = rect.X;
        float y = rect.Y + 1.5f;
        float w = rect.Width;
        float h = rect.Height - 3f;

        var backTab = new MacVectorPath();
        backTab.MoveTo(x + 1.5f, y + 1f);
        backTab.LineTo(x + w * 0.42f, y + 1f);
        backTab.LineTo(x + w * 0.54f, y + 3.2f);
        backTab.LineTo(x + w - 1.5f, y + 3.2f);
        backTab.QuadTo(x + w, y + 3.2f, x + w, y + 4.8f);
        backTab.LineTo(x + w, y + h - 1.5f);
        backTab.QuadTo(x + w, y + h, x + w - 1.6f, y + h);
        backTab.LineTo(x + 1.6f, y + h);
        backTab.QuadTo(x, y + h, x, y + h - 1.5f);
        backTab.LineTo(x, y + 2.5f);
        backTab.QuadTo(x, y + 1f, x + 1.5f, y + 1f);
        backTab.Close();

        MacColor top = selected ? MacColor.FromRgba(255, 255, 255, 0.96) : MacColor.FromHex("#79C7FF");
        MacColor bottom = selected ? MacColor.FromRgba(235, 245, 255, 0.88) : MacColor.FromHex("#3A9BF5");
        MacColor border = selected
            ? MacColor.FromRgba(255, 255, 255, 0.55)
            : MacColor.FromHex(theme.IsDark ? "#2373C7" : "#2D85DB");

        canvas.DrawPath(
            backTab,
            MacLinearGradientBrush.Vertical(ApplyElementOpacity(top), ApplyElementOpacity(bottom)),
            stroke: ApplyElementOpacity(border),
            strokeWidth: 0.7f,
            roundCap: true);

        // Subtle Finder folder crease highlight
        canvas.DrawLine(
            new MacPoint(x + 1.5f, y + 4.6f),
            new MacPoint(x + w - 1.5f, y + 4.6f),
            ApplyElementOpacity(MacColor.FromRgba(255, 255, 255, selected ? 0.55 : 0.45)),
            0.75f,
            roundCap: true);
    }

    private void DrawFinderDocumentIcon(IMacCanvas canvas, MacRect rect, MacTheme theme, bool selected, bool dimmed)
    {
        float x = rect.X + 2.2f;
        float y = rect.Y + 1f;
        float w = rect.Width - 4.4f;
        float h = rect.Height - 2f;
        float fold = 4.2f;

        var page = new MacVectorPath();
        page.MoveTo(x + 1.4f, y);
        page.LineTo(x + w - fold, y);
        page.LineTo(x + w, y + fold);
        page.LineTo(x + w, y + h - 1.4f);
        page.QuadTo(x + w, y + h, x + w - 1.4f, y + h);
        page.LineTo(x + 1.4f, y + h);
        page.QuadTo(x, y + h, x, y + h - 1.4f);
        page.LineTo(x, y + 1.4f);
        page.QuadTo(x, y, x + 1.4f, y);
        page.Close();

        MacColor fill = selected
            ? MacColor.FromRgba(255, 255, 255, 0.92)
            : theme.IsDark
                ? MacColor.FromHex("#3A3A3D")
                : MacColor.White;
        MacColor stroke = selected
            ? MacColor.FromRgba(255, 255, 255, 0.55)
            : theme.IsDark
                ? MacColor.FromRgba(255, 255, 255, 0.30)
                : MacColor.FromRgba(0, 0, 0, 0.28);

        double dimFactor = dimmed && !selected ? 0.50 : 1.0;
        canvas.DrawPath(
            page,
            new MacSolidBrush(ApplyElementOpacity(fill.MultiplyOpacity(dimFactor))),
            stroke: ApplyElementOpacity(stroke.MultiplyOpacity(dimFactor)),
            strokeWidth: 0.85f,
            roundCap: true);

        // Folded corner dog-ear
        var ear = new MacVectorPath();
        ear.MoveTo(x + w - fold, y);
        ear.LineTo(x + w - fold, y + fold);
        ear.LineTo(x + w, y + fold);
        canvas.DrawPath(ear, fill: null, stroke: ApplyElementOpacity(stroke.MultiplyOpacity(dimFactor)), strokeWidth: 0.75f, roundCap: true);
    }

    private static string FormatFileSize(long bytes)
    {
        if (bytes < 0) return "--";
        if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        if (bytes < 1024L * 1024L)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.#} KB", bytes / 1024.0);
        if (bytes < 1024L * 1024L * 1024L)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.#} MB", bytes / (1024.0 * 1024.0));
        return string.Format(CultureInfo.InvariantCulture, "{0:0.##} GB", bytes / (1024.0 * 1024.0 * 1024.0));
    }

    private static string FormatModifiedDate(DateTime? modifiedUtc)
    {
        if (!modifiedUtc.HasValue)
            return "--";

        DateTime dt = modifiedUtc.Value.Kind == DateTimeKind.Utc
            ? modifiedUtc.Value.ToLocalTime()
            : modifiedUtc.Value;

        DateTime today = DateTime.Today;
        if (dt.Date == today)
            return MacLocalization.Current.Format("fileDialog.todayTimeFormat", dt.ToString("HH:mm", CultureInfo.InvariantCulture));
        if (dt.Date == today.AddDays(-1))
            return MacLocalization.Current.Format("fileDialog.yesterdayTimeFormat", dt.ToString("HH:mm", CultureInfo.InvariantCulture));

        return MacLocalization.Current.IsChinese
            ? dt.ToString("yyyy年M月d日", CultureInfo.InvariantCulture)
            : dt.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
    }

    private enum SortColumn
    {
        Name = 0,
        Kind = 1,
        Size = 2,
        Modified = 3
    }

    public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Dialog;

    public override string GetAccessibilityName()
    {
        if (!string.IsNullOrWhiteSpace(AccessibilityName))
            return AccessibilityName!;
        if (!string.IsNullOrWhiteSpace(Name))
            return Name!;
        return _mode switch
        {
            MacFileDialogMode.SaveFile => "Save File Dialog",
            MacFileDialogMode.SelectFolder => "Select Folder Dialog",
            _ => "Open File Dialog"
        };
    }

    public override string? GetAccessibilityValue()
    {
        if (!string.IsNullOrWhiteSpace(_selectedPath))
            return _selectedPath;
        if (!string.IsNullOrWhiteSpace(_currentDirectory))
            return _currentDirectory;
        return null;
    }
}
