using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Theme;

namespace MacUIMvvmApp.ViewModels;

/// <summary>
/// View-layer window coordination contract consumed by <see cref="MainViewModel"/>
/// so the ViewModel remains strictly decoupled from UI controls and visual-tree types.
/// </summary>
public interface IWorkspaceWindowService
{
    int OpenChildWindowCount { get; }

    event Action<int>? OpenChildWindowCountChanged;

    bool TryOpenInspectorWindow(int inspectorIndex, out string windowTitle);

    bool TryOpenPreferencesDialog();

    void CloseAllChildWindows();
}

/// <summary>
/// Pure MVVM application ViewModel demonstrating <see cref="MacBindableValidationObject"/>
/// (<c>INotifyDataErrorInfo</c>), <see cref="MacObservableProperty{T}"/>, <see cref="MacObservableList{T}"/>,
/// <see cref="MacRelayCommand"/>, <see cref="MacAsyncRelayCommand"/>, <see cref="MacFileDialog"/>,
/// and <see cref="MacMessage"/> without constructing any UI controls.
/// </summary>
public sealed class MainViewModel : MacBindableValidationObject, IDisposable
{
    private string _documentTitle;
    private string _authorEmail = "designer@macui.dev";
    private string _selectedFilePath = string.Empty;
    private string _statusText;
    private bool _isExporting;
    private double _exportProgress;
    private int _visualStyleIndex;
    private bool _isDefaultDocumentTitle = true;
    private bool _isDefaultStatusText = true;
    private bool _updatingLocalizedDefaults;
    private bool _syncingTheme;
    private int _inspectorSequence;
    private IWorkspaceWindowService? _windowService;
    private readonly IDisposable _darkModeSubscription;
    private readonly IDisposable _windowCountSubscription;
    private bool _disposed;

    public MainViewModel(IWorkspaceWindowService? windowService = null)
    {
        _documentTitle = GetDefaultDocumentTitle();
        _statusText = GetDefaultStatusText();
        _visualStyleIndex = MacConfig.IsLiquidGlass ? 1 : 0;

        IsDarkMode = new MacObservableProperty<bool>(MacConfig.IsDark);
        _darkModeSubscription = IsDarkMode.Subscribe(isDark =>
        {
            if (_syncingTheme)
                return;

            _syncingTheme = true;
            try
            {
                MacConfig.SetDarkMode(isDark);
            }
            finally
            {
                _syncingTheme = false;
            }
        }, emitInitial: false);

        OpenWindowCount = new MacObservableProperty<int>(0);
        WindowCountText = OpenWindowCount.Select(FormatWindowCountText);

        RecentEvents = new MacObservableList<string>();

        OpenFileCommand = new MacRelayCommand(ExecuteOpenFile);
        SaveFileCommand = new MacRelayCommand(ExecuteSaveFile, CanSaveOrExport);
        ExportReportCommand = new MacAsyncRelayCommand(
            ExecuteExportReportAsync,
            CanSaveOrExport,
            allowConcurrentExecutions: false,
            onException: OnExportException);
        CancelExportCommand = new MacRelayCommand(
            () => ExportReportCommand.Cancel(),
            () => ExportReportCommand.CanBeCanceled);
        OpenInspectorWindowCommand = new MacRelayCommand(ExecuteOpenInspectorWindow);
        OpenSettingsDialogCommand = new MacRelayCommand(ExecuteOpenSettingsDialog);
        CloseAllChildWindowsCommand = new MacRelayCommand(
            ExecuteCloseAllChildWindows,
            () => OpenWindowCount.Value > 0);
        ToggleLanguageCommand = new MacRelayCommand(() => MacConfig.ToggleLanguage());

        ExportReportCommand.IsRunningChanged += OnExportRunningChanged;
        ExportReportCommand.CanExecuteChanged += OnExportCanExecuteChanged;

        _windowCountSubscription = OpenWindowCount.Subscribe(
            _ => CloseAllChildWindowsCommand.NotifyCanExecuteChanged(),
            emitInitial: false);

        MacConfig.ThemeChanged += OnGlobalThemeChanged;

        ValidateAll();

        if (windowService != null)
            AttachWindowService(windowService);
    }

    public string DocumentTitle
    {
        get => _documentTitle;
        set
        {
            if (SetProperty(ref _documentTitle, value ?? string.Empty))
            {
                if (!_updatingLocalizedDefaults)
                    _isDefaultDocumentTitle = false;

                ValidateDocumentTitle();
                OnPropertyChanged(nameof(DocumentSnapshotText));
                NotifyActionCommandsCanExecuteChanged();
            }
        }
    }

    public string AuthorEmail
    {
        get => _authorEmail;
        set
        {
            if (SetProperty(ref _authorEmail, value ?? string.Empty))
            {
                ValidateAuthorEmail();
                OnPropertyChanged(nameof(DocumentSnapshotText));
                NotifyActionCommandsCanExecuteChanged();
            }
        }
    }

    public string SelectedFilePath
    {
        get => _selectedFilePath;
        set
        {
            if (SetProperty(ref _selectedFilePath, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(SelectedFileDisplayText));
                OnPropertyChanged(nameof(DocumentSnapshotText));
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        set
        {
            if (SetProperty(ref _statusText, value ?? string.Empty) && !_updatingLocalizedDefaults)
                _isDefaultStatusText = false;
        }
    }

    public bool IsExporting
    {
        get => _isExporting;
        private set => SetProperty(ref _isExporting, value);
    }

    public double ExportProgress
    {
        get => _exportProgress;
        private set => SetProperty(ref _exportProgress, value);
    }

    public int VisualStyleIndex
    {
        get => _visualStyleIndex;
        set
        {
            int normalized = value == 1 ? 1 : 0;
            if (!SetProperty(ref _visualStyleIndex, normalized) || _syncingTheme)
                return;

            _syncingTheme = true;
            try
            {
                MacConfig.SetVisualStyle(normalized == 1 ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);
            }
            finally
            {
                _syncingTheme = false;
            }
        }
    }

    public string SelectedFileDisplayText =>
        string.IsNullOrWhiteSpace(SelectedFilePath)
            ? T("当前文件：尚未选择", "Current file: none selected")
            : T($"当前文件：{SelectedFilePath}", $"Current file: {SelectedFilePath}");

    public string DocumentSnapshotText
    {
        get
        {
            string pathDisplay = string.IsNullOrWhiteSpace(SelectedFilePath)
                ? T("（尚未选择文件）", "(no file selected)")
                : SelectedFilePath;

            return T(
                $"文档标题：{DocumentTitle}\n作者邮箱：{AuthorEmail}\n当前路径：{pathDisplay}",
                $"Document Title: {DocumentTitle}\nAuthor Email: {AuthorEmail}\nCurrent Path: {pathDisplay}");
        }
    }

    public string RecentEventsText =>
        RecentEvents.Count == 0
            ? T("暂无记录。尝试校验表单、异步导出或新建检查器窗口。", "No events yet. Try validating the form, running async export, or spawning an inspector window.")
            : string.Join(Environment.NewLine, RecentEvents);

    public MacObservableProperty<bool> IsDarkMode { get; }

    public MacObservableProperty<int> OpenWindowCount { get; }

    public MacObservableProperty<string> WindowCountText { get; }

    public MacObservableList<string> RecentEvents { get; }

    public MacRelayCommand OpenFileCommand { get; }

    public MacRelayCommand SaveFileCommand { get; }

    public MacAsyncRelayCommand ExportReportCommand { get; }

    public MacRelayCommand CancelExportCommand { get; }

    public MacRelayCommand OpenInspectorWindowCommand { get; }

    public MacRelayCommand OpenSettingsDialogCommand { get; }

    public MacRelayCommand CloseAllChildWindowsCommand { get; }

    public MacRelayCommand ToggleLanguageCommand { get; }

    public void AttachWindowService(IWorkspaceWindowService? windowService)
    {
        if (ReferenceEquals(_windowService, windowService))
            return;

        if (_windowService != null)
            _windowService.OpenChildWindowCountChanged -= OnOpenChildWindowCountChanged;

        _windowService = windowService;

        if (_windowService != null)
        {
            _windowService.OpenChildWindowCountChanged += OnOpenChildWindowCountChanged;
            OpenWindowCount.Value = _windowService.OpenChildWindowCount;
        }
        else
        {
            OpenWindowCount.Value = 0;
        }
    }

    public bool ValidateAll()
    {
        ValidateDocumentTitle();
        ValidateAuthorEmail();
        NotifyActionCommandsCanExecuteChanged();
        return !HasErrors;
    }

    public void RefreshLocalizedText()
    {
        _updatingLocalizedDefaults = true;
        try
        {
            if (_isDefaultDocumentTitle)
                DocumentTitle = GetDefaultDocumentTitle();

            if (_isDefaultStatusText)
                StatusText = GetDefaultStatusText();
        }
        finally
        {
            _updatingLocalizedDefaults = false;
        }

        ValidateAll();
        WindowCountText.Value = FormatWindowCountText(OpenWindowCount.Value);
        OnPropertyChanged(nameof(SelectedFileDisplayText));
        OnPropertyChanged(nameof(DocumentSnapshotText));
        OnPropertyChanged(nameof(RecentEventsText));
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ExportReportCommand.Cancel();
        ExportReportCommand.IsRunningChanged -= OnExportRunningChanged;
        ExportReportCommand.CanExecuteChanged -= OnExportCanExecuteChanged;
        MacConfig.ThemeChanged -= OnGlobalThemeChanged;
        AttachWindowService(null);
        _darkModeSubscription.Dispose();
        _windowCountSubscription.Dispose();
        WindowCountText.Detach();
    }

    private bool CanSaveOrExport() =>
        !HasErrors &&
        !string.IsNullOrWhiteSpace(DocumentTitle) &&
        !string.IsNullOrWhiteSpace(AuthorEmail);

    private void ValidateDocumentTitle()
    {
        string trimmed = _documentTitle.Trim();
        if (!MacValidationRules.Required(trimmed))
        {
            SetError(nameof(DocumentTitle), T("文档标题不能为空。", "Document title is required."));
        }
        else if (!MacValidationRules.MinLength(trimmed, 3))
        {
            SetError(nameof(DocumentTitle), T("文档标题至少需要 3 个字符。", "Document title must be at least 3 characters."));
        }
        else if (!MacValidationRules.MaxLength(trimmed, 60))
        {
            SetError(nameof(DocumentTitle), T("文档标题不能超过 60 个字符。", "Document title cannot exceed 60 characters."));
        }
        else
        {
            ClearErrors(nameof(DocumentTitle));
        }
    }

    private void ValidateAuthorEmail()
    {
        string trimmed = _authorEmail.Trim();
        if (!MacValidationRules.Required(trimmed))
        {
            SetError(nameof(AuthorEmail), T("作者邮箱不能为空。", "Author email is required."));
        }
        else if (!MacValidationRules.Email(trimmed))
        {
            SetError(nameof(AuthorEmail), T("请输入有效的电子邮箱地址。", "Please enter a valid email address."));
        }
        else
        {
            ClearErrors(nameof(AuthorEmail));
        }
    }

    private void NotifyActionCommandsCanExecuteChanged()
    {
        SaveFileCommand.NotifyCanExecuteChanged();
        ExportReportCommand.NotifyCanExecuteChanged();
    }

    private void OnExportRunningChanged(bool isRunning)
    {
        IsExporting = isRunning;
        CancelExportCommand.NotifyCanExecuteChanged();
    }

    private void OnExportCanExecuteChanged(object? sender, EventArgs e)
    {
        CancelExportCommand.NotifyCanExecuteChanged();
    }

    private void OnExportException(Exception ex)
    {
        if (_disposed)
            return;

        ExportProgress = 0d;
        StatusText = T($"异步导出失败：{ex.Message}", $"Async export failed: {ex.Message}");
        RecordEvent(StatusText);
        MacMessage.Error(StatusText);
    }

    private void OnGlobalThemeChanged(MacTheme theme)
    {
        if (_syncingTheme)
            return;

        _syncingTheme = true;
        try
        {
            IsDarkMode.Value = theme.IsDark;
            VisualStyleIndex = theme.IsLiquidGlass ? 1 : 0;
        }
        finally
        {
            _syncingTheme = false;
        }
    }

    private void OnOpenChildWindowCountChanged(int count)
    {
        OpenWindowCount.Value = count;
    }

    private void ExecuteOpenFile()
    {
        MacFileDialogResult result = MacFileDialog.OpenFile(
            title: T("选择文档文件", "Open Document"),
            filters: new[]
            {
                new MacFileDialogFilter(T("文本与 Markdown", "Text & Markdown"), "txt", "md", "json"),
                new MacFileDialogFilter(T("所有文件", "All Files"), "*")
            });

        if (!result.Confirmed || string.IsNullOrWhiteSpace(result.FirstPath))
        {
            StatusText = T("已取消打开文件。", "File open cancelled.");
            MacMessage.Info(StatusText);
            return;
        }

        SelectedFilePath = result.FirstPath!;
        DocumentTitle = Path.GetFileNameWithoutExtension(SelectedFilePath);
        StatusText = T($"已打开：{SelectedFilePath}", $"Opened: {SelectedFilePath}");
        RecordEvent(StatusText);
        MacMessage.Success(T($"已载入文档「{DocumentTitle}」", $"Loaded \"{DocumentTitle}\""));
    }

    private void ExecuteSaveFile()
    {
        if (!ValidateAll())
        {
            StatusText = T("请先修正表单中的校验错误后再保存。", "Please fix validation errors before saving.");
            MacMessage.Warning(StatusText);
            return;
        }

        string suggested = string.IsNullOrWhiteSpace(DocumentTitle) ? "document.txt" : DocumentTitle.Trim() + ".txt";
        MacFileDialogResult result = MacFileDialog.SaveFile(
            title: T("保存文档", "Save Document"),
            suggestedFileName: suggested,
            filters: new[]
            {
                new MacFileDialogFilter(T("文本文件", "Text Files"), "txt"),
                new MacFileDialogFilter(T("Markdown 文件", "Markdown Files"), "md")
            },
            defaultExtension: "txt");

        if (!result.Confirmed || string.IsNullOrWhiteSpace(result.FirstPath))
        {
            StatusText = T("已取消保存。", "Save cancelled.");
            MacMessage.Info(StatusText);
            return;
        }

        SelectedFilePath = result.FirstPath!;
        StatusText = T($"已选择保存路径：{SelectedFilePath}", $"Save target selected: {SelectedFilePath}");
        RecordEvent(StatusText);
        MacMessage.Success(T($"已准备好保存到「{Path.GetFileName(SelectedFilePath)}」", $"Ready to save \"{Path.GetFileName(SelectedFilePath)}\""));
    }

    private async Task ExecuteExportReportAsync(CancellationToken ct)
    {
        if (!ValidateAll())
        {
            StatusText = T("请先修正表单中的校验错误后再导出。", "Please fix validation errors before exporting.");
            MacMessage.Warning(StatusText);
            return;
        }

        ExportProgress = 0d;
        StatusText = T(
            $"正在异步导出「{DocumentTitle.Trim()}」...",
            $"Exporting \"{DocumentTitle.Trim()}\" asynchronously...");
        RecordEvent(StatusText);

        try
        {
            const int totalSteps = 5;
            for (int step = 1; step <= totalSteps; step++)
            {
                ct.ThrowIfCancellationRequested();
                await Task.Delay(240, ct);
                ExportProgress = step * (100d / totalSteps);
                StatusText = T(
                    $"正在导出报告（{step}/{totalSteps}）...",
                    $"Exporting report ({step}/{totalSteps})...");
            }

            string summary = T(
                $"已完成异步导出「{DocumentTitle.Trim()}」（作者：{AuthorEmail.Trim()}）。",
                $"Async export completed for \"{DocumentTitle.Trim()}\" (Author: {AuthorEmail.Trim()}).");
            StatusText = summary;
            RecordEvent(summary);
            MacMessage.Success(summary);
        }
        catch (OperationCanceledException)
        {
            if (!_disposed)
            {
                ExportProgress = 0d;
                StatusText = T("已取消异步导出。", "Async export cancelled.");
                RecordEvent(StatusText);
                MacMessage.Info(StatusText);
            }

            throw;
        }
    }

    private void ExecuteOpenInspectorWindow()
    {
        if (_windowService == null)
        {
            StatusText = T("当前主机不支持创建独立子窗口。", "Active host cannot spawn child windows.");
            MacMessage.Warning(StatusText);
            return;
        }

        int index = ++_inspectorSequence;
        if (_windowService.TryOpenInspectorWindow(index, out string windowTitle))
        {
            StatusText = T($"已打开子窗口：{windowTitle}", $"Opened child window: {windowTitle}");
            RecordEvent(StatusText);
            MacMessage.Success(StatusText);
        }
        else
        {
            StatusText = T("当前主机不支持创建独立子窗口。", "Active host cannot spawn child windows.");
            MacMessage.Warning(StatusText);
        }
    }

    private void ExecuteOpenSettingsDialog()
    {
        if (_windowService == null)
        {
            StatusText = T("当前主机不支持创建模态对话框窗口。", "Active host cannot spawn dialog windows.");
            MacMessage.Warning(StatusText);
            return;
        }

        if (_windowService.TryOpenPreferencesDialog())
        {
            StatusText = T("已打开偏好设置对话框窗口。", "Opened preferences dialog window.");
            RecordEvent(StatusText);
        }
        else
        {
            StatusText = T("当前主机不支持创建模态对话框窗口。", "Active host cannot spawn dialog windows.");
            MacMessage.Warning(StatusText);
        }
    }

    private void ExecuteCloseAllChildWindows()
    {
        if (_windowService == null)
            return;

        _windowService.CloseAllChildWindows();
        StatusText = T("已关闭全部受管子窗口。", "Closed all managed child windows.");
        RecordEvent(StatusText);
        MacMessage.Info(StatusText);
    }

    private void RecordEvent(string entry)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss");
        RecentEvents.Insert(0, $"[{timestamp}] {entry}");
        while (RecentEvents.Count > 6)
            RecentEvents.RemoveAt(RecentEvents.Count - 1);

        OnPropertyChanged(nameof(RecentEventsText));
    }

    private static string FormatWindowCountText(int count) =>
        T($"已打开子窗口：{count}", $"Open child windows: {count}");

    private static string GetDefaultDocumentTitle() =>
        T("未命名文档", "Untitled Document");

    private static string GetDefaultStatusText() =>
        T("就绪：可校验表单、异步导出或创建子窗口。", "Ready: validate the form, run async export, or spawn a child window.");

    private static string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);
}
