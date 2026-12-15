using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;

namespace MacUI.Sharp.Facades;

/// <summary>
/// Unified cross-platform facade for native OS open-file, save-file, and folder-picker dialogs
/// (Win32 COM/comdlg32, Linux XDG Portal/zenity/kdialog).
/// Platform backends auto-register their provider on startup; unit tests may register a mock provider.
/// </summary>
public static class MacFileDialog
{
    private static readonly object Sync = new();
    private static IMacFileDialogProvider? _provider;

    /// <summary>
    /// Gets a value indicating whether a native or custom file dialog provider is currently registered.
    /// </summary>
    public static bool HasProvider
    {
        get
        {
            lock (Sync)
                return _provider != null;
        }
    }

    /// <summary>
    /// Registers the active <see cref="IMacFileDialogProvider"/> used for native OS file dialogs.
    /// </summary>
    /// <param name="provider">The platform or custom file dialog provider to register.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="provider"/> is <see langword="null"/>.</exception>
    public static void RegisterProvider(IMacFileDialogProvider provider)
    {
        if (provider == null)
            throw new ArgumentNullException(nameof(provider));

        lock (Sync)
            _provider = provider;
    }

    /// <summary>
    /// Clears any registered provider (primarily for unit test isolation).
    /// </summary>
    public static void ClearProvider()
    {
        lock (Sync)
            _provider = null;
    }

    /// <summary>
    /// Opens a single-file native OS picker dialog.
    /// </summary>
    /// <param name="title">Optional dialog title text.</param>
    /// <param name="filters">Optional file extension filters displayed in the dialog.</param>
    /// <param name="initialDirectory">Optional starting directory path.</param>
    /// <param name="ownerHandle">Optional native owner window handle; falls back to the active <see cref="MacUIContext.Window"/> handle when <see cref="IntPtr.Zero"/>.</param>
    /// <returns>A <see cref="MacFileDialogResult"/> containing the selected path, or <see cref="MacFileDialogResult.Cancelled"/> when cancelled or when no provider is registered.</returns>
    public static MacFileDialogResult OpenFile(
        string? title = null,
        IReadOnlyList<MacFileDialogFilter>? filters = null,
        string? initialDirectory = null,
        IntPtr ownerHandle = default)
    {
        return OpenFiles(new MacOpenFileOptions
        {
            Title = title,
            Filters = filters ?? Array.Empty<MacFileDialogFilter>(),
            InitialDirectory = initialDirectory,
            AllowMultiple = false,
            OwnerHandle = ResolveOwnerHandle(ownerHandle)
        });
    }

    /// <summary>
    /// Opens a native OS file picker dialog with full options (including multi-select).
    /// </summary>
    /// <param name="options">Open-file dialog configuration options.</param>
    /// <returns>A <see cref="MacFileDialogResult"/> containing the selected path(s), or <see cref="MacFileDialogResult.Cancelled"/> when cancelled or when no provider is registered.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
    public static MacFileDialogResult OpenFiles(MacOpenFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        IMacFileDialogProvider? provider = GetProvider();
        if (provider == null)
            return MacFileDialogResult.Cancelled;

        var effectiveOptions = new MacOpenFileOptions
        {
            Title = options.Title,
            InitialDirectory = options.InitialDirectory,
            AllowMultiple = options.AllowMultiple,
            Filters = options.Filters ?? Array.Empty<MacFileDialogFilter>(),
            OwnerHandle = ResolveOwnerHandle(options.OwnerHandle)
        };

        return provider.ShowOpenFileDialog(effectiveOptions) ?? MacFileDialogResult.Cancelled;
    }

    /// <summary>
    /// Opens a native OS save-file dialog.
    /// </summary>
    /// <param name="title">Optional dialog title text.</param>
    /// <param name="suggestedFileName">Optional initial file name suggested to the user.</param>
    /// <param name="filters">Optional file extension filters displayed in the dialog.</param>
    /// <param name="defaultExtension">Optional default file extension appended when omitted by the user.</param>
    /// <param name="initialDirectory">Optional starting directory path.</param>
    /// <param name="ownerHandle">Optional native owner window handle; falls back to the active <see cref="MacUIContext.Window"/> handle when <see cref="IntPtr.Zero"/>.</param>
    /// <returns>A <see cref="MacFileDialogResult"/> containing the chosen destination path, or <see cref="MacFileDialogResult.Cancelled"/> when cancelled or when no provider is registered.</returns>
    public static MacFileDialogResult SaveFile(
        string? title = null,
        string? suggestedFileName = null,
        IReadOnlyList<MacFileDialogFilter>? filters = null,
        string? defaultExtension = null,
        string? initialDirectory = null,
        IntPtr ownerHandle = default)
    {
        return SaveFile(new MacSaveFileOptions
        {
            Title = title,
            SuggestedFileName = suggestedFileName,
            Filters = filters ?? Array.Empty<MacFileDialogFilter>(),
            DefaultExtension = defaultExtension,
            InitialDirectory = initialDirectory,
            OwnerHandle = ResolveOwnerHandle(ownerHandle)
        });
    }

    /// <summary>
    /// Opens a native OS save-file dialog with full options.
    /// </summary>
    /// <param name="options">Save-file dialog configuration options.</param>
    /// <returns>A <see cref="MacFileDialogResult"/> containing the chosen destination path, or <see cref="MacFileDialogResult.Cancelled"/> when cancelled or when no provider is registered.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
    public static MacFileDialogResult SaveFile(MacSaveFileOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        IMacFileDialogProvider? provider = GetProvider();
        if (provider == null)
            return MacFileDialogResult.Cancelled;

        var effectiveOptions = new MacSaveFileOptions
        {
            Title = options.Title,
            InitialDirectory = options.InitialDirectory,
            SuggestedFileName = options.SuggestedFileName,
            DefaultExtension = options.DefaultExtension,
            Filters = options.Filters ?? Array.Empty<MacFileDialogFilter>(),
            OwnerHandle = ResolveOwnerHandle(options.OwnerHandle)
        };

        return provider.ShowSaveFileDialog(effectiveOptions) ?? MacFileDialogResult.Cancelled;
    }

    /// <summary>
    /// Opens a native OS folder picker dialog.
    /// </summary>
    /// <param name="title">Optional dialog title text.</param>
    /// <param name="initialDirectory">Optional starting directory path.</param>
    /// <param name="ownerHandle">Optional native owner window handle; falls back to the active <see cref="MacUIContext.Window"/> handle when <see cref="IntPtr.Zero"/>.</param>
    /// <returns>A <see cref="MacFileDialogResult"/> containing the selected folder path, or <see cref="MacFileDialogResult.Cancelled"/> when cancelled or when no provider is registered.</returns>
    public static MacFileDialogResult OpenFolder(
        string? title = null,
        string? initialDirectory = null,
        IntPtr ownerHandle = default)
    {
        return OpenFolder(new MacFolderPickerOptions
        {
            Title = title,
            InitialDirectory = initialDirectory,
            OwnerHandle = ResolveOwnerHandle(ownerHandle)
        });
    }

    /// <summary>
    /// Opens a native OS folder picker dialog with full options.
    /// </summary>
    /// <param name="options">Folder picker dialog configuration options.</param>
    /// <returns>A <see cref="MacFileDialogResult"/> containing the selected folder path, or <see cref="MacFileDialogResult.Cancelled"/> when cancelled or when no provider is registered.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
    public static MacFileDialogResult OpenFolder(MacFolderPickerOptions options)
    {
        if (options == null)
            throw new ArgumentNullException(nameof(options));

        IMacFileDialogProvider? provider = GetProvider();
        if (provider == null)
            return MacFileDialogResult.Cancelled;

        var effectiveOptions = new MacFolderPickerOptions
        {
            Title = options.Title,
            InitialDirectory = options.InitialDirectory,
            OwnerHandle = ResolveOwnerHandle(options.OwnerHandle)
        };

        return provider.ShowFolderPickerDialog(effectiveOptions) ?? MacFileDialogResult.Cancelled;
    }

    /// <summary>
    /// Asynchronously wraps <see cref="OpenFile(string, IReadOnlyList{MacFileDialogFilter}, string, IntPtr)"/> for async/await callers.
    /// </summary>
    /// <param name="title">Optional dialog title text.</param>
    /// <param name="filters">Optional file extension filters displayed in the dialog.</param>
    /// <param name="initialDirectory">Optional starting directory path.</param>
    /// <param name="ownerHandle">Optional native owner window handle; falls back to the active <see cref="MacUIContext.Window"/> handle when <see cref="IntPtr.Zero"/>.</param>
    /// <returns>A completed task containing the resulting <see cref="MacFileDialogResult"/>.</returns>
    public static Task<MacFileDialogResult> OpenFileAsync(
        string? title = null,
        IReadOnlyList<MacFileDialogFilter>? filters = null,
        string? initialDirectory = null,
        IntPtr ownerHandle = default) =>
        Task.FromResult(OpenFile(title, filters, initialDirectory, ownerHandle));

    /// <summary>
    /// Asynchronously wraps <see cref="SaveFile(string, string, IReadOnlyList{MacFileDialogFilter}, string, string, IntPtr)"/> for async/await callers.
    /// </summary>
    /// <param name="title">Optional dialog title text.</param>
    /// <param name="suggestedFileName">Optional initial file name suggested to the user.</param>
    /// <param name="filters">Optional file extension filters displayed in the dialog.</param>
    /// <param name="defaultExtension">Optional default file extension appended when omitted by the user.</param>
    /// <param name="initialDirectory">Optional starting directory path.</param>
    /// <param name="ownerHandle">Optional native owner window handle; falls back to the active <see cref="MacUIContext.Window"/> handle when <see cref="IntPtr.Zero"/>.</param>
    /// <returns>A completed task containing the resulting <see cref="MacFileDialogResult"/>.</returns>
    public static Task<MacFileDialogResult> SaveFileAsync(
        string? title = null,
        string? suggestedFileName = null,
        IReadOnlyList<MacFileDialogFilter>? filters = null,
        string? defaultExtension = null,
        string? initialDirectory = null,
        IntPtr ownerHandle = default) =>
        Task.FromResult(SaveFile(title, suggestedFileName, filters, defaultExtension, initialDirectory, ownerHandle));

    /// <summary>
    /// Asynchronously wraps <see cref="OpenFolder(string, string, IntPtr)"/> for async/await callers.
    /// </summary>
    /// <param name="title">Optional dialog title text.</param>
    /// <param name="initialDirectory">Optional starting directory path.</param>
    /// <param name="ownerHandle">Optional native owner window handle; falls back to the active <see cref="MacUIContext.Window"/> handle when <see cref="IntPtr.Zero"/>.</param>
    /// <returns>A completed task containing the resulting <see cref="MacFileDialogResult"/>.</returns>
    public static Task<MacFileDialogResult> OpenFolderAsync(
        string? title = null,
        string? initialDirectory = null,
        IntPtr ownerHandle = default) =>
        Task.FromResult(OpenFolder(title, initialDirectory, ownerHandle));

    private static IMacFileDialogProvider? GetProvider()
    {
        lock (Sync)
            return _provider;
    }

    private static IntPtr ResolveOwnerHandle(IntPtr explicitHandle)
    {
        if (explicitHandle != IntPtr.Zero)
            return explicitHandle;

        return MacUIContext.Window?.NativeHandle ?? IntPtr.Zero;
    }
}
