using System;
using System.Collections.Generic;
using System.IO;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacUIMvvmApp.ViewModels;

/// <summary>
/// Application view model demonstrating <see cref="MacBindableObject"/>,
/// <see cref="MacObservableProperty{T}"/>, <see cref="MacObservableList{T}"/>,
/// <see cref="MacRelayCommand"/>, <see cref="MacFileDialog"/>, <see cref="MacMessage"/>,
/// and multi-window orchestration via <see cref="MacWindowManager"/>.
/// </summary>
public sealed class MainViewModel : MacBindableObject
{
    private string _documentTitle;
    private string _selectedFilePath = string.Empty;
    private string _statusText;
    private bool _isDefaultDocumentTitle = true;
    private bool _isDefaultStatusText = true;
    private bool _updatingLocalizedDefaults;
    private int _inspectorSequence;
    private MacWindowRoot? _ownerRoot;

    public MainViewModel()
    {
        _documentTitle = GetDefaultDocumentTitle();
        _statusText = GetDefaultStatusText();

        IsDarkMode = new MacObservableProperty<bool>(MacConfig.IsDark);
        IsDarkMode.Subscribe(isDark => MacConfig.SetDarkMode(isDark), emitInitial: false);

        OpenWindowCount = new MacObservableProperty<int>(0);
        WindowCountText = OpenWindowCount.Select(count =>
            T($"已打开子窗口：{count}", $"Open child windows: {count}"));

        RecentEvents = new MacObservableList<string>();

        OpenFileCommand = new MacRelayCommand(ExecuteOpenFile);
        SaveFileCommand = new MacRelayCommand(ExecuteSaveFile, () => !string.IsNullOrWhiteSpace(DocumentTitle));
        OpenInspectorWindowCommand = new MacRelayCommand(ExecuteOpenInspectorWindow);
        OpenSettingsDialogCommand = new MacRelayCommand(ExecuteOpenSettingsDialog);
        CloseAllChildWindowsCommand = new MacRelayCommand(ExecuteCloseAllChildWindows, () => OpenWindowCount.Value > 0);
        ToggleLanguageCommand = new MacRelayCommand(() => MacConfig.ToggleLanguage());

        OpenWindowCount.Subscribe(_ => CloseAllChildWindowsCommand.NotifyCanExecuteChanged(), emitInitial: false);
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
                SaveFileCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string SelectedFilePath
    {
        get => _selectedFilePath;
        set => SetProperty(ref _selectedFilePath, value ?? string.Empty);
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

    public MacObservableProperty<bool> IsDarkMode { get; }

    public MacObservableProperty<int> OpenWindowCount { get; }

    public MacObservableProperty<string> WindowCountText { get; }

    public MacObservableList<string> RecentEvents { get; }

    public MacRelayCommand OpenFileCommand { get; }

    public MacRelayCommand SaveFileCommand { get; }

    public MacRelayCommand OpenInspectorWindowCommand { get; }

    public MacRelayCommand OpenSettingsDialogCommand { get; }

    public MacRelayCommand CloseAllChildWindowsCommand { get; }

    public MacRelayCommand ToggleLanguageCommand { get; }

    public void AttachOwnerRoot(MacWindowRoot root)
    {
        _ownerRoot = root;
        RefreshChildWindowCount();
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

        RefreshChildWindowCount();
        WindowCountText.Value = T(
            $"已打开子窗口：{OpenWindowCount.Value}",
            $"Open child windows: {OpenWindowCount.Value}");
        OnPropertyChanged(nameof(DocumentTitle));
        OnPropertyChanged(nameof(StatusText));
    }

    public void RefreshChildWindowCount()
    {
        IReadOnlyList<MacManagedWindow> windows = MacWindowManager.Windows;
        int childCount = 0;
        for (int i = 0; i < windows.Count; i++)
        {
            if (!windows[i].IsClosed && !ReferenceEquals(windows[i].Root, _ownerRoot))
                childCount++;
        }

        OpenWindowCount.Value = childCount;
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

    private void ExecuteOpenInspectorWindow()
    {
        int index = ++_inspectorSequence;
        var options = new MacWindowOptions
        {
            Title = T($"属性检查器 #{index}", $"Inspector #{index}"),
            Width = 520,
            Height = 360,
            MinWidth = 400,
            MinHeight = 280,
            BorderlessCustomChrome = true,
            Resizable = true,
            StartCentered = true
        };

        try
        {
            var childSubscriptions = new List<IDisposable>();
            MacManagedWindow managed = MacWindowManager.Open(
                options,
                contentFactory: _ => BuildInspectorContent(index, childSubscriptions),
                owner: _ownerRoot,
                modal: false);

            for (int i = 0; i < childSubscriptions.Count; i++)
                managed.AddBinding(childSubscriptions[i]);

            TrackChildWindowClose(managed);
            RefreshChildWindowCount();
            StatusText = T($"已打开子窗口：{options.Title}", $"Opened child window: {options.Title}");
            RecordEvent(StatusText);
            MacMessage.Success(StatusText);
        }
        catch (InvalidOperationException)
        {
            StatusText = T("当前主机不支持创建独立子窗口。", "Active host cannot spawn child windows.");
            MacMessage.Warning(StatusText);
        }
    }

    private void ExecuteOpenSettingsDialog()
    {
        var options = new MacWindowOptions
        {
            Title = T("工作区偏好设置", "Workspace Preferences"),
            Width = 480,
            Height = 320,
            MinWidth = 420,
            MinHeight = 280,
            BorderlessCustomChrome = true,
            Resizable = false,
            StartCentered = true
        };

        try
        {
            IPlatformWindow? dialogWindow = null;
            var dialogSubscriptions = new List<IDisposable>();
            MacManagedWindow managed = MacWindowManager.OpenDialog(
                options,
                contentFactory: _ => BuildPreferencesDialogContent(() => dialogWindow?.Close(), dialogSubscriptions),
                owner: _ownerRoot,
                configure: (_, childWindow) =>
                {
                    dialogWindow = childWindow;
                });

            for (int i = 0; i < dialogSubscriptions.Count; i++)
                managed.AddBinding(dialogSubscriptions[i]);

            TrackChildWindowClose(managed);
            RefreshChildWindowCount();
            StatusText = T("已打开偏好设置对话框窗口。", "Opened preferences dialog window.");
            RecordEvent(StatusText);
        }
        catch (InvalidOperationException)
        {
            StatusText = T("当前主机不支持创建模态对话框窗口。", "Active host cannot spawn dialog windows.");
            MacMessage.Warning(StatusText);
        }
    }

    private void ExecuteCloseAllChildWindows()
    {
        IReadOnlyList<MacManagedWindow> windows = MacWindowManager.Windows;
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            MacManagedWindow managed = windows[i];
            if (!managed.IsClosed && !ReferenceEquals(managed.Root, _ownerRoot))
                managed.Close();
        }

        RefreshChildWindowCount();
        StatusText = T("已关闭全部受管子窗口。", "Closed all managed child windows.");
        RecordEvent(StatusText);
        MacMessage.Info(StatusText);
    }

    private MacElement BuildInspectorContent(int index, List<IDisposable> subscriptions)
    {
        var titleLabel = new MacLabel(
            T($"实时绑定检查器 #{index}", $"Live-Bound Inspector #{index}"),
            MacTypographyRole.Title2);

        var docLabel = new MacLabel(
            FormatDocumentSnapshot(),
            MacTypographyRole.Body)
        {
            WordWrap = true
        };

        subscriptions.Add(Subscribe(nameof(DocumentTitle), () => docLabel.Text = FormatDocumentSnapshot()));
        subscriptions.Add(Subscribe(nameof(SelectedFilePath), () => docLabel.Text = FormatDocumentSnapshot()));

        var darkToggle = new MacSwitch(IsDarkMode.Value, T("同步全局深色模式", "Sync Global Dark Mode"));
        darkToggle.Toggled += isDark => IsDarkMode.Value = isDark;
        subscriptions.Add(IsDarkMode.Subscribe(isDark => darkToggle.IsOn = isDark, emitInitial: false));

        return new MacCard(
            T("MVVM 状态快照", "MVVM State Snapshot"),
            T("与主窗口共享同一份 MainViewModel 状态", "Shares live MainViewModel state with the main window"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                .AddRange(titleLabel, docLabel, darkToggle)
        }.WithMargin(20f);
    }

    private MacElement BuildPreferencesDialogContent(Action closeDialog, List<IDisposable> subscriptions)
    {
        var darkSwitch = new MacSwitch(IsDarkMode.Value, T("深色模式", "Dark Mode"));
        darkSwitch.Toggled += isDark => IsDarkMode.Value = isDark;
        subscriptions.Add(IsDarkMode.Subscribe(isDark => darkSwitch.IsOn = isDark, emitInitial: false));

        var styleControl = new MacSegmentedControl(
            T("经典 Sequoia", "Classic Sequoia"),
            T("液态玻璃", "Liquid Glass"))
        {
            SelectedIndex = MacConfig.IsLiquidGlass ? 1 : 0
        };
        styleControl.SelectedIndexChanged += idx =>
            MacConfig.SetVisualStyle(idx == 1 ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic);

        var closeBtn = new MacPushButton(T("完成", "Done"), MacButtonVariant.Primary);
        closeBtn.Clicked += () =>
        {
            MacMessage.Success(T("偏好设置已实时应用。", "Preferences applied live."));
            closeDialog();
        };

        return new MacCard(
            T("全局外观设置", "Global Appearance"),
            T("更改会实时同步到主窗口与全部子窗口", "Changes synchronize across the main window and all child windows"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 14f)
                .AddRange(darkSwitch, styleControl, closeBtn)
        }.WithMargin(20f);
    }

    private string FormatDocumentSnapshot()
    {
        string pathDisplay = string.IsNullOrWhiteSpace(SelectedFilePath)
            ? T("（尚未选择文件）", "(no file selected)")
            : SelectedFilePath;

        return T(
            $"文档标题：{DocumentTitle}\n当前路径：{pathDisplay}",
            $"Document Title: {DocumentTitle}\nCurrent Path: {pathDisplay}");
    }

    private void RecordEvent(string entry)
    {
        string timestamp = DateTime.Now.ToString("HH:mm:ss");
        RecentEvents.Insert(0, $"[{timestamp}] {entry}");
        while (RecentEvents.Count > 6)
            RecentEvents.RemoveAt(RecentEvents.Count - 1);
    }

    private void TrackChildWindowClose(MacManagedWindow managed)
    {
        if (managed.IsClosed)
        {
            RefreshChildWindowCount();
            return;
        }

        Action? onWindowClosed = null;
        Action<MacManagedWindow>? onManagedClosed = null;

        void DetachAndRefresh()
        {
            if (onWindowClosed != null)
            {
                managed.Window.Closed -= onWindowClosed;
                onWindowClosed = null;
            }

            if (onManagedClosed != null)
            {
                MacWindowManager.WindowClosed -= onManagedClosed;
                onManagedClosed = null;
            }

            RefreshChildWindowCount();
        }

        onWindowClosed = DetachAndRefresh;
        onManagedClosed = closed =>
        {
            if (ReferenceEquals(closed, managed))
                DetachAndRefresh();
        };

        managed.Window.Closed += onWindowClosed;
        MacWindowManager.WindowClosed += onManagedClosed;
    }

    private static string GetDefaultDocumentTitle() =>
        T("未命名文档", "Untitled Document");

    private static string GetDefaultStatusText() =>
        T("就绪：可打开文件或创建子窗口。", "Ready: open a file or spawn a child window.");

    private static string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);
}
