using System;
using System.Collections.Generic;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Animation;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Desktop;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using MacUIMvvmApp.ViewModels;

namespace MacUIMvvmApp;

internal static class Program
{
    private const string PageWorkspace = "workspace";
    private const string PageWindows = "windows";
    private static bool _isRefreshing;

    [STAThread]
    private static void Main()
    {
        const string initialLanguage = "zh-CN";
        MacConfig.Language = initialLanguage;

        using var viewModel = new MainViewModel();
        string activePage = PageWorkspace;
        var pageHost = new MacTransitionContentControl
        {
            FollowGlobalConfig = true,
            Transition = MacPageTransitionKind.SlideVertical,
            DurationSeconds = 0.24
        };

        MacDesktopApp.Create()
            .UseTitle("MacUIMvvmApp", T("MVVM 多窗口工作台", "MVVM Multi-Window Workspace"))
            .UseSize(1080, 740, minWidth: 780, minHeight: 540)
            .UseHighDpi(true)
            .UseTextRendering(MacTextRenderingMode.Auto)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseLanguage(initialLanguage)
            .UseSidebar(root =>
            {
                var windowService = new WorkspaceWindowService(root, viewModel);
                viewModel.AttachWindowService(windowService);

                var sidebar = new MacSidebar();
                PopulateSidebar(sidebar, activePage);

                sidebar.SelectionChanged += item =>
                {
                    if (_isRefreshing || string.Equals(activePage, item.Id, StringComparison.Ordinal))
                        return;

                    MacTransitionDirection direction = GetPageIndex(item.Id) >= GetPageIndex(activePage)
                        ? MacTransitionDirection.Forward
                        : MacTransitionDirection.Backward;
                    activePage = item.Id;
                    NavigatePage(root, pageHost, viewModel, activePage, direction);
                };

                Action<string> onLanguageChanged = _ =>
                {
                    viewModel.RefreshLocalizedText();
                    RefreshLocalizedShell(root, sidebar, pageHost, viewModel, activePage);
                };

                MacConfig.LanguageChanged += onLanguageChanged;

                Action? onDetached = null;
                onDetached = () =>
                {
                    MacConfig.LanguageChanged -= onLanguageChanged;
                    root.DetachedFromVisualTree -= onDetached;
                    viewModel.AttachWindowService(null);
                    windowService.Dispose();
                };
                root.DetachedFromVisualTree += onDetached;

                return sidebar;
            })
            .UseContent(root =>
            {
                pageHost.TransitionTo(
                    MainViewBuilder.BuildPageContent(root, viewModel, activePage),
                    overrideTransition: MacPageTransitionKind.None);
                return pageHost;
            })
            .Run();
    }

    private static string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);

    private static int GetPageIndex(string pageId) =>
        string.Equals(pageId, PageWindows, StringComparison.Ordinal) ? 1 : 0;

    private static void PopulateSidebar(MacSidebar sidebar, string selectedId)
    {
        sidebar.ClearItems();
        sidebar
            .AddItem(new MacSidebarItem(
                PageWorkspace,
                T("文档与校验", "Document & Validation"),
                MacIconGlyph.Folder,
                Section: T("工作区", "Workspace")))
            .AddItem(new MacSidebarItem(
                PageWindows,
                T("多窗口管理", "Multi-Window"),
                MacIconGlyph.Layers,
                Section: T("工作区", "Workspace")));

        sidebar.SelectedId = selectedId;
    }

    private static void NavigatePage(
        MacWindowRoot root,
        MacTransitionContentControl pageHost,
        MainViewModel viewModel,
        string activePage,
        MacTransitionDirection direction,
        MacPageTransitionKind? overrideTransition = null)
    {
        pageHost.TransitionTo(
            MainViewBuilder.BuildPageContent(root, viewModel, activePage),
            direction,
            overrideTransition: overrideTransition);
    }

    private static void RefreshLocalizedShell(
        MacWindowRoot root,
        MacSidebar sidebar,
        MacTransitionContentControl pageHost,
        MainViewModel viewModel,
        string activePage)
    {
        if (_isRefreshing)
            return;

        _isRefreshing = true;
        try
        {
            root.TitleBar.Subtitle = T("MVVM 多窗口工作台", "MVVM Multi-Window Workspace");
            PopulateSidebar(sidebar, activePage);
            NavigatePage(
                root,
                pageHost,
                viewModel,
                activePage,
                MacTransitionDirection.Auto,
                overrideTransition: MacPageTransitionKind.CrossFade);
        }
        finally
        {
            _isRefreshing = false;
        }
    }
}

internal static class MainViewBuilder
{
    public static MacElement BuildPageContent(MacWindowRoot root, MainViewModel vm, string activePage)
    {
        MacElement page = string.Equals(activePage, "windows", StringComparison.Ordinal)
            ? BuildMultiWindowPage(vm)
            : BuildWorkspacePage(root, vm);

        return new MacScrollViewer
        {
            Content = page
        };
    }

    public static MacElement BuildWorkspacePage(MacWindowRoot root, MainViewModel vm)
    {
        var page = new MacStackPanel(MacOrientation.Vertical, 16f);
        MacBindingScope scope = MacBindingScope.AttachTo(page);

        var heading = new MacLabel(
            T("纯 MVVM、表单校验与异步命令", "Pure MVVM, Form Validation & Async Commands"),
            MacTypographyRole.LargeTitle);

        var runtimeLead = new MacLabel(
            T(
                $"基于 MacDesktopApp 零反射引导与当前渲染API：{root.ActiveBackendLabel}，支持 NativeAOT 裁剪与多窗口实时状态同步。",
                $"Powered by reflection-free MacDesktopApp and active graphics API: {root.ActiveBackendLabel}, ready for NativeAOT trimming and live multi-window state sync."),
            MacTypographyRole.Footnote)
        {
            IsSecondary = true,
            WordWrap = true
        };

        var titleInput = new MacTextField(T("输入文档标题（3–60 个字符）...", "Enter document title (3–60 chars)..."));
        titleInput.BindText(
                vm,
                nameof(MainViewModel.DocumentTitle),
                m => m.DocumentTitle,
                (m, text) => m.DocumentTitle = text)
            .DisposeWith(scope);

        var titleField = new MacFormField(
            label: T("文档标题", "Document Title"),
            input: titleInput,
            isRequired: true,
            validator: () => MacDataErrorInfoBinder.Evaluate(vm, nameof(MainViewModel.DocumentTitle)),
            hint: T("清空或少于 3 个字符将实时触发 INotifyDataErrorInfo 校验错误", "Clearing or entering fewer than 3 characters triggers live INotifyDataErrorInfo validation"));
        titleField.BindValidation(vm, nameof(MainViewModel.DocumentTitle)).DisposeWith(scope);

        var emailInput = new MacTextField(T("输入作者邮箱...", "Enter author email..."));
        emailInput.BindText(
                vm,
                nameof(MainViewModel.AuthorEmail),
                m => m.AuthorEmail,
                (m, text) => m.AuthorEmail = text)
            .DisposeWith(scope);

        var emailField = new MacFormField(
            label: T("作者邮箱", "Author Email"),
            input: emailInput,
            isRequired: true,
            validator: () => MacDataErrorInfoBinder.Evaluate(vm, nameof(MainViewModel.AuthorEmail)),
            hint: T("例如：designer@macui.dev", "Example: designer@macui.dev"));
        emailField.BindValidation(vm, nameof(MainViewModel.AuthorEmail)).DisposeWith(scope);

        var documentForm = new MacForm(12f)
        {
            ValidateOnChange = true
        }
            .AddField(titleField)
            .AddField(emailField);

        Action<string> submitOnEnter = _ =>
        {
            if (documentForm.TrySubmit() && vm.SaveFileCommand.CanExecute(null))
                vm.SaveFileCommand.Execute(null);
        };
        titleInput.Submitted += submitOnEnter;
        emailInput.Submitted += submitOnEnter;

        var pathLabel = new MacLabel(vm.SelectedFileDisplayText, MacTypographyRole.Footnote)
        {
            IsSecondary = true,
            WordWrap = true
        };
        pathLabel.BindText(vm, nameof(MainViewModel.SelectedFileDisplayText), m => m.SelectedFileDisplayText)
            .DisposeWith(scope);

        var openBtn = new MacPushButton(T("打开文件...", "Open File..."), MacButtonVariant.Primary)
        {
            Icon = MacIconGlyph.Folder,
            Command = vm.OpenFileCommand
        };

        var saveBtn = new MacPushButton(T("另存为...", "Save As..."), MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Save,
            Command = vm.SaveFileCommand
        };

        var exportBtn = new MacPushButton(T("异步导出报告", "Async Export"), MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Export,
            Command = vm.ExportReportCommand
        };

        var cancelExportBtn = new MacPushButton(T("取消导出", "Cancel Export"), MacButtonVariant.Destructive)
        {
            Icon = MacIconGlyph.Close,
            Command = vm.CancelExportCommand
        };

        var langBtn = new MacPushButton(T("切换为 English", "Switch to 简体中文"), MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Settings,
            Command = vm.ToggleLanguageCommand
        };

        var primaryActionsRow = new MacWrapPanel(MacOrientation.Horizontal, itemSpacing: 10f, lineSpacing: 8f)
            .AddRange(openBtn, saveBtn, exportBtn, cancelExportBtn, langBtn);

        var exportProgressBar = new MacProgressBar(vm.ExportProgress, 100d);
        exportProgressBar.BindValue(vm, nameof(MainViewModel.ExportProgress), m => m.ExportProgress)
            .DisposeWith(scope);
        exportProgressBar.BindVisible(vm, nameof(MainViewModel.IsExporting), m => m.IsExporting)
            .DisposeWith(scope);

        var darkSwitch = new MacSwitch(vm.IsDarkMode.Value, T("深色模式（双向绑定）", "Dark Mode (Two-Way Bound)"));
        darkSwitch.BindIsOn(
                vm.IsDarkMode,
                nameof(MacObservableProperty<bool>.Value),
                p => p.Value,
                (p, isDark) => p.Value = isDark)
            .DisposeWith(scope);

        var statusLabel = new MacLabel(vm.StatusText, MacTypographyRole.Callout)
        {
            WordWrap = true
        };
        statusLabel.BindText(vm, nameof(MainViewModel.StatusText), m => m.StatusText)
            .DisposeWith(scope);

        var documentCard = new MacCard(
            T("文档表单与异步命令（MainViewModel）", "Document Form & Async Commands (MainViewModel)"),
            T(
                "演示 MacBindableValidationObject、MacFormField 校验、MacPushButton.Command 与 MacAsyncRelayCommand",
                "Demonstrates MacBindableValidationObject, MacFormField validation, MacPushButton.Command, and MacAsyncRelayCommand"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                .AddRange(documentForm, pathLabel, primaryActionsRow, exportProgressBar, darkSwitch, statusLabel)
        };

        var logLabel = new MacLabel(vm.RecentEventsText, MacTypographyRole.Footnote)
        {
            IsSecondary = true,
            WordWrap = true
        };
        logLabel.BindText(vm, nameof(MainViewModel.RecentEventsText), m => m.RecentEventsText)
            .DisposeWith(scope);

        var logCard = new MacCard(
            T("最近操作记录（MacObservableList）", "Recent Activity (MacObservableList)"))
        {
            Content = logLabel
        };

        return page
            .AddRange(heading, runtimeLead, documentCard, logCard)
            .WithPadding(24f);
    }

    public static MacElement BuildMultiWindowPage(MainViewModel vm)
    {
        var page = new MacStackPanel(MacOrientation.Vertical, 16f);
        MacBindingScope scope = MacBindingScope.AttachTo(page);

        var heading = new MacLabel(
            T("多窗口协调（MacWindowManager）", "Multi-Window Orchestration (MacWindowManager)"),
            MacTypographyRole.LargeTitle);

        var countLabel = new MacLabel(vm.WindowCountText.Value, MacTypographyRole.Headline);
        countLabel.BindText(
                vm.WindowCountText,
                nameof(MacObservableProperty<string>.Value),
                p => p.Value)
            .DisposeWith(scope);

        var openInspectorBtn = new MacPushButton(T("新建检查器窗口", "New Inspector Window"), MacButtonVariant.Primary)
        {
            Icon = MacIconGlyph.Plus,
            Command = vm.OpenInspectorWindowCommand
        };

        var openDialogBtn = new MacPushButton(T("打开偏好设置对话框", "Open Preferences Dialog"), MacButtonVariant.Secondary)
        {
            Icon = MacIconGlyph.Sliders,
            Command = vm.OpenSettingsDialogCommand
        };

        var closeAllBtn = new MacPushButton(T("关闭全部子窗口", "Close All Child Windows"), MacButtonVariant.Destructive)
        {
            Icon = MacIconGlyph.Close,
            Command = vm.CloseAllChildWindowsCommand
        };

        var controlsRow = new MacWrapPanel(MacOrientation.Horizontal, itemSpacing: 10f, lineSpacing: 8f)
            .AddRange(openInspectorBtn, openDialogBtn, closeAllBtn);

        var windowCard = new MacCard(
            T("受管子窗口控制", "Managed Child Windows"),
            T(
                "通过 IWorkspaceWindowService 与 MacBindingScope 打开工具窗口或模态对话框，自动共享主题与 ViewModel 状态并在关闭时零泄漏释放",
                "Spawn tool windows or modal dialogs via IWorkspaceWindowService and MacBindingScope with shared theme, live ViewModel state, and automatic cleanup on close"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 14f)
                .AddRange(countLabel, controlsRow)
        };

        return page
            .AddRange(heading, windowCard)
            .WithPadding(24f);
    }

    public static MacElement BuildInspectorContent(int index, MainViewModel vm)
    {
        var titleLabel = new MacLabel(
            T($"实时绑定检查器 #{index}", $"Live-Bound Inspector #{index}"),
            MacTypographyRole.Title2);

        var docLabel = new MacLabel(vm.DocumentSnapshotText, MacTypographyRole.Body)
        {
            WordWrap = true
        };

        var darkToggle = new MacSwitch(vm.IsDarkMode.Value, T("同步全局深色模式", "Sync Global Dark Mode"));

        var card = new MacCard(
            T("MVVM 状态快照", "MVVM State Snapshot"),
            T("与主窗口共享同一份 MainViewModel 状态", "Shares live MainViewModel state with the main window"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                .AddRange(titleLabel, docLabel, darkToggle)
        };

        MacBindingScope scope = MacBindingScope.AttachTo(card);
        docLabel.BindText(vm, nameof(MainViewModel.DocumentSnapshotText), m => m.DocumentSnapshotText)
            .DisposeWith(scope);
        darkToggle.BindIsOn(
                vm.IsDarkMode,
                nameof(MacObservableProperty<bool>.Value),
                p => p.Value,
                (p, isDark) => p.Value = isDark)
            .DisposeWith(scope);

        return card.WithMargin(20f);
    }

    public static MacElement BuildPreferencesDialogContent(MainViewModel vm, Action closeDialog)
    {
        var darkSwitch = new MacSwitch(vm.IsDarkMode.Value, T("深色模式", "Dark Mode"));

        var styleControl = new MacSegmentedControl(
            T("经典 Sequoia", "Classic Sequoia"),
            T("液态玻璃", "Liquid Glass"));

        var closeBtn = new MacPushButton(T("完成", "Done"), MacButtonVariant.Primary)
        {
            Icon = MacIconGlyph.Check
        };
        closeBtn.Clicked += () =>
        {
            MacMessage.Success(T("偏好设置已实时应用。", "Preferences applied live."));
            closeDialog();
        };

        var card = new MacCard(
            T("全局外观设置", "Global Appearance"),
            T("更改会实时同步到主窗口与全部子窗口", "Changes synchronize across the main window and all child windows"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 14f)
                .AddRange(darkSwitch, styleControl, closeBtn)
        };

        MacBindingScope scope = MacBindingScope.AttachTo(card);
        darkSwitch.BindIsOn(
                vm.IsDarkMode,
                nameof(MacObservableProperty<bool>.Value),
                p => p.Value,
                (p, isDark) => p.Value = isDark)
            .DisposeWith(scope);
        styleControl.BindSelectedIndex(
                vm,
                nameof(MainViewModel.VisualStyleIndex),
                m => m.VisualStyleIndex,
                (m, idx) => m.VisualStyleIndex = idx)
            .DisposeWith(scope);

        return card.WithMargin(20f);
    }

    private static string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);
}

internal sealed class WorkspaceWindowService : IWorkspaceWindowService, IDisposable
{
    private readonly MacWindowRoot _ownerRoot;
    private readonly MainViewModel _viewModel;
    private bool _disposed;

    public WorkspaceWindowService(MacWindowRoot ownerRoot, MainViewModel viewModel)
    {
        _ownerRoot = ownerRoot ?? throw new ArgumentNullException(nameof(ownerRoot));
        _viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));

        MacWindowManager.WindowOpened += OnManagedWindowChanged;
        MacWindowManager.WindowClosed += OnManagedWindowChanged;
    }

    public event Action<int>? OpenChildWindowCountChanged;

    public int OpenChildWindowCount => CountOpenChildWindows();

    public bool TryOpenInspectorWindow(int inspectorIndex, out string windowTitle)
    {
        windowTitle = T($"属性检查器 #{inspectorIndex}", $"Inspector #{inspectorIndex}");
        var options = new MacWindowOptions
        {
            Title = windowTitle,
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
            MacWindowManager.Open(
                options,
                contentFactory: _ => MainViewBuilder.BuildInspectorContent(inspectorIndex, _viewModel),
                owner: _ownerRoot,
                modal: false);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public bool TryOpenPreferencesDialog()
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
            MacWindowManager.OpenDialog(
                options,
                contentFactory: _ => MainViewBuilder.BuildPreferencesDialogContent(
                    _viewModel,
                    () => dialogWindow?.Close()),
                owner: _ownerRoot,
                configure: (_, childWindow) => dialogWindow = childWindow);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public void CloseAllChildWindows()
    {
        IReadOnlyList<MacManagedWindow> windows = MacWindowManager.Windows;
        for (int i = windows.Count - 1; i >= 0; i--)
        {
            MacManagedWindow managed = windows[i];
            if (!managed.IsClosed && !ReferenceEquals(managed.Root, _ownerRoot))
                managed.Close();
        }

        OpenChildWindowCountChanged?.Invoke(CountOpenChildWindows());
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        MacWindowManager.WindowOpened -= OnManagedWindowChanged;
        MacWindowManager.WindowClosed -= OnManagedWindowChanged;
    }

    private void OnManagedWindowChanged(MacManagedWindow _)
    {
        if (_disposed)
            return;

        OpenChildWindowCountChanged?.Invoke(CountOpenChildWindows());
    }

    private int CountOpenChildWindows()
    {
        IReadOnlyList<MacManagedWindow> windows = MacWindowManager.Windows;
        int childCount = 0;
        for (int i = 0; i < windows.Count; i++)
        {
            if (!windows[i].IsClosed && !ReferenceEquals(windows[i].Root, _ownerRoot))
                childCount++;
        }

        return childCount;
    }

    private static string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);
}
