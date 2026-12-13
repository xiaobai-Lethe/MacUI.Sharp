using System;
using System.Collections.Generic;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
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
    private static readonly List<IDisposable> ViewSubscriptions = new();
    private static bool _isRefreshing;

    [STAThread]
    private static void Main()
    {
        const string initialLanguage = "zh-CN";
        MacConfig.Language = initialLanguage;

        var viewModel = new MainViewModel();
        string activePage = PageWorkspace;

        MacApp.Create()
            .UseTitle("MacUIMvvmApp", T("MVVM 多窗口工作台", "MVVM Multi-Window Workspace"))
            .UseSize(1080, 720, minWidth: 760, minHeight: 500)
            .UseHighDpi(true)
            .UseTextRendering(MacTextRenderingMode.Auto)
            .UseTheme(MacThemeMode.Light, MacVisualStyle.LiquidGlass, MacAccentColor.Blue)
            .UseLanguage(initialLanguage)
            .UseSidebar(root =>
            {
                viewModel.AttachOwnerRoot(root);

                var sidebar = new MacSidebar();
                PopulateSidebar(sidebar, activePage);

                sidebar.SelectionChanged += item =>
                {
                    if (_isRefreshing)
                        return;

                    activePage = item.Id;
                    RefreshShell(root, sidebar, viewModel, activePage);
                };

                MacConfig.LanguageChanged += _ =>
                {
                    viewModel.RefreshLocalizedText();
                    RefreshShell(root, sidebar, viewModel, activePage);
                };

                return sidebar;
            })
            .UseContent(root =>
            {
                viewModel.AttachOwnerRoot(root);
                return BuildPageContent(viewModel, activePage);
            })
            .Run();

        DisposeViewSubscriptions();
    }

    private static string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);

    private static void PopulateSidebar(MacSidebar sidebar, string selectedId)
    {
        sidebar.ClearItems();
        sidebar
            .AddItem(new MacSidebarItem(
                PageWorkspace,
                T("文档与绑定", "Document & MVVM"),
                MacIconGlyph.Folder,
                Section: T("工作区", "Workspace")))
            .AddItem(new MacSidebarItem(
                PageWindows,
                T("多窗口管理", "Multi-Window"),
                MacIconGlyph.Layers,
                Section: T("工作区", "Workspace")));

        sidebar.SelectedId = selectedId;
    }

    private static void RefreshShell(
        MacWindowRoot root,
        MacSidebar sidebar,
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

            if (root.Content is MacFeedbackHost feedbackHost)
                feedbackHost.Content = BuildPageContent(viewModel, activePage);
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private static MacElement BuildPageContent(MainViewModel vm, string activePage)
    {
        DisposeViewSubscriptions();

        MacElement page = string.Equals(activePage, PageWindows, StringComparison.Ordinal)
            ? BuildMultiWindowPage(vm)
            : BuildWorkspacePage(vm);

        return new MacScrollViewer
        {
            Content = page
        };
    }

    private static MacElement BuildWorkspacePage(MainViewModel vm)
    {
        var heading = new MacLabel(
            T("MVVM 绑定与原生文件对话框", "MVVM Binding & Native File Dialogs"),
            MacTypographyRole.LargeTitle);

        var titleField = new MacTextField(T("输入文档标题...", "Enter document title..."))
        {
            Text = vm.DocumentTitle
        };
        titleField.TextChanged += text => vm.DocumentTitle = text;
        ViewSubscriptions.Add(vm.Subscribe(nameof(MainViewModel.DocumentTitle), () =>
        {
            if (!string.Equals(titleField.Text, vm.DocumentTitle, StringComparison.Ordinal))
                titleField.Text = vm.DocumentTitle;
        }));

        var pathLabel = new MacLabel(FormatSelectedPath(vm.SelectedFilePath), MacTypographyRole.Footnote)
        {
            IsSecondary = true,
            WordWrap = true
        };
        ViewSubscriptions.Add(vm.Subscribe(nameof(MainViewModel.SelectedFilePath), () =>
            pathLabel.Text = FormatSelectedPath(vm.SelectedFilePath)));

        var openBtn = BindCommand(
            new MacPushButton(T("打开文件...", "Open File..."), MacButtonVariant.Primary)
            {
                Icon = MacIconGlyph.Folder
            },
            vm.OpenFileCommand);

        var saveBtn = BindCommand(
            new MacPushButton(T("另存为...", "Save As..."), MacButtonVariant.Secondary)
            {
                Icon = MacIconGlyph.Check
            },
            vm.SaveFileCommand);

        var langBtn = BindCommand(
            new MacPushButton(T("切换为 English", "Switch to 简体中文"), MacButtonVariant.Secondary)
            {
                Icon = MacIconGlyph.Settings
            },
            vm.ToggleLanguageCommand);

        var buttonRow = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(openBtn, saveBtn, langBtn);

        var darkSwitch = new MacSwitch(vm.IsDarkMode.Value, T("深色模式 (双向绑定)", "Dark Mode (Two-Way Bound)"));
        darkSwitch.Toggled += isDark => vm.IsDarkMode.Value = isDark;
        ViewSubscriptions.Add(vm.IsDarkMode.Subscribe(isDark => darkSwitch.IsOn = isDark, emitInitial: false));

        var statusLabel = new MacLabel(vm.StatusText, MacTypographyRole.Callout)
        {
            WordWrap = true
        };
        ViewSubscriptions.Add(vm.Subscribe(nameof(MainViewModel.StatusText), () =>
            statusLabel.Text = vm.StatusText));

        var documentCard = new MacCard(
            T("文档视图模型（MainViewModel）", "Document ViewModel (MainViewModel)"),
            T("演示 MacBindableObject、MacRelayCommand 与 MacFileDialog", "Demonstrates MacBindableObject, MacRelayCommand, and MacFileDialog"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 12f)
                .AddRange(titleField, pathLabel, buttonRow, darkSwitch, statusLabel)
        };

        var logLabel = new MacLabel(FormatRecentEvents(vm), MacTypographyRole.Footnote)
        {
            IsSecondary = true,
            WordWrap = true
        };
        Action onEventsChanged = () => logLabel.Text = FormatRecentEvents(vm);
        vm.RecentEvents.Changed += onEventsChanged;
        ViewSubscriptions.Add(new DelegateDisposable(() => vm.RecentEvents.Changed -= onEventsChanged));

        var logCard = new MacCard(
            T("最近操作记录（MacObservableList）", "Recent Activity (MacObservableList)"))
        {
            Content = logLabel
        };

        return new MacStackPanel(MacOrientation.Vertical, 16f)
            .AddRange(heading, documentCard, logCard)
            .WithPadding(24f);
    }

    private static MacElement BuildMultiWindowPage(MainViewModel vm)
    {
        var heading = new MacLabel(
            T("多窗口协调（MacWindowManager）", "Multi-Window Orchestration (MacWindowManager)"),
            MacTypographyRole.LargeTitle);

        var countLabel = new MacLabel(vm.WindowCountText.Value, MacTypographyRole.Headline);
        ViewSubscriptions.Add(vm.WindowCountText.Subscribe(text => countLabel.Text = text, emitInitial: true));

        var openInspectorBtn = BindCommand(
            new MacPushButton(T("新建检查器窗口", "New Inspector Window"), MacButtonVariant.Primary)
            {
                Icon = MacIconGlyph.Plus
            },
            vm.OpenInspectorWindowCommand);

        var openDialogBtn = BindCommand(
            new MacPushButton(T("打开偏好设置对话框", "Open Preferences Dialog"), MacButtonVariant.Secondary)
            {
                Icon = MacIconGlyph.Sliders
            },
            vm.OpenSettingsDialogCommand);

        var closeAllBtn = BindCommand(
            new MacPushButton(T("关闭全部子窗口", "Close All Child Windows"), MacButtonVariant.Destructive)
            {
                Icon = MacIconGlyph.Close
            },
            vm.CloseAllChildWindowsCommand);

        var controlsRow = new MacStackPanel(MacOrientation.Horizontal, 10f)
        {
            VerticalChildAlignment = MacVerticalAlignment.Center
        }.AddRange(openInspectorBtn, openDialogBtn, closeAllBtn);

        var windowCard = new MacCard(
            T("受管子窗口控制", "Managed Child Windows"),
            T("打开独立工具窗口或模态对话框，并自动共享主题与 ViewModel 状态", "Spawn non-modal tool windows or modal dialogs sharing theme and ViewModel state"))
        {
            Content = new MacStackPanel(MacOrientation.Vertical, 14f)
                .AddRange(countLabel, controlsRow)
        };

        return new MacStackPanel(MacOrientation.Vertical, 16f)
            .AddRange(heading, windowCard)
            .WithPadding(24f);
    }

    private static MacPushButton BindCommand(MacPushButton button, IMacCommand command)
    {
        button.IsEnabled = command.CanExecute(null);
        button.Clicked += () =>
        {
            if (command.CanExecute(null))
                command.Execute(null);
        };

        EventHandler onCanExecuteChanged = (_, _) => button.IsEnabled = command.CanExecute(null);
        command.CanExecuteChanged += onCanExecuteChanged;
        ViewSubscriptions.Add(new DelegateDisposable(() => command.CanExecuteChanged -= onCanExecuteChanged));
        return button;
    }

    private static string FormatSelectedPath(string path) =>
        string.IsNullOrWhiteSpace(path)
            ? T("当前文件：尚未选择", "Current file: none selected")
            : T($"当前文件：{path}", $"Current file: {path}");

    private static string FormatRecentEvents(MainViewModel vm)
    {
        if (vm.RecentEvents.Count == 0)
            return T("暂无记录。尝试打开文件或新建一个检查器窗口。", "No events yet. Try opening a file or spawning an inspector window.");

        return string.Join(Environment.NewLine, vm.RecentEvents);
    }

    private static void DisposeViewSubscriptions()
    {
        for (int i = 0; i < ViewSubscriptions.Count; i++)
            ViewSubscriptions[i].Dispose();
        ViewSubscriptions.Clear();
    }

    private sealed class DelegateDisposable : IDisposable
    {
        private Action? _dispose;

        public DelegateDisposable(Action dispose) => _dispose = dispose;

        public void Dispose()
        {
            Action? action = _dispose;
            _dispose = null;
            action?.Invoke();
        }
    }
}
