using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using MacNotes.Models;
using MacNotes.Services;
using MacNotes.ViewModels;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacNotes;

/// <summary>
/// Builds the authentic 3-pane Apple Notes-style Markdown desktop workspace and standalone secondary
/// pop-out note windows for MacNotes using <see cref="MacWindowRoot"/>, <see cref="MacNotesViewModel"/>,
/// and <see cref="MacWindowManager"/>.
/// </summary>
public static class MacNotesWindowFactory
{
    private const float SidebarWidth = 216f;
    private const float NoteListPaneWidth = 250f;
    private const float EditorMinPaneWidth = 220f;
    private const float SplitterTrackWidth = 8f;

    private static readonly MacColor UnsavedDotColor = MacColor.FromHex("#FF9F0A");
    private static readonly MacColor SavedDotColor = MacColor.FromHex("#30D158");

    private static readonly MacColor[] BrandAccentPresets =
    {
        MacColor.FromHex("#0A84FF"), // Apple Blue
        MacColor.FromHex("#FF9F0A"), // Apple Notes Amber
        MacColor.FromHex("#AF52DE"), // Purple
        MacColor.FromHex("#30D158"), // Emerald
        MacColor.FromHex("#FF375F")  // Rose
    };

    /// <summary>
    /// Creates a configured <see cref="MacWindowRoot"/> hosting the complete 3-pane MacNotes desktop workspace.
    /// Alias for <see cref="CreateWindow(MacNotesViewModel, bool, bool)"/>.
    /// </summary>
    /// <param name="viewModel">Optional <see cref="MacNotesViewModel"/> to bind; creates a sample-seeded instance when <see langword="null"/>.</param>
    /// <param name="enableDevTools">When <see langword="true"/>, attaches the built-in <c>F12</c> DevTools inspector overlay.</param>
    /// <param name="openDevTools">When <see langword="true"/> and <paramref name="enableDevTools"/> is enabled, immediately opens the DevTools overlay.</param>
    /// <returns>The configured <see cref="MacWindowRoot"/> instance.</returns>
    public static MacWindowRoot Create(
        MacNotesViewModel? viewModel = null,
        bool enableDevTools = true,
        bool openDevTools = false) =>
        CreateWindow(viewModel, enableDevTools, openDevTools);

    /// <summary>
    /// Creates a configured <see cref="MacWindowRoot"/> hosting the complete 3-pane MacNotes Markdown notes studio:
    /// unified macOS titlebar + toolbar, folder sidebar with live counts, searchable note list with pin indicators
    /// and excerpts, split Markdown code editor + live <see cref="MacMarkdownView"/> preview with draggable
    /// <see cref="MacGridSplitter"/>, status bar, multi-window pop-out support, and optional <c>F12</c> DevTools.
    /// </summary>
    /// <param name="viewModel">Optional <see cref="MacNotesViewModel"/> to bind; creates a sample-seeded instance when <see langword="null"/>.</param>
    /// <param name="enableDevTools">When <see langword="true"/>, attaches the built-in <c>F12</c> DevTools inspector overlay.</param>
    /// <param name="openDevTools">When <see langword="true"/> and <paramref name="enableDevTools"/> is enabled, immediately opens the DevTools overlay.</param>
    /// <returns>The configured <see cref="MacWindowRoot"/> instance.</returns>
    public static MacWindowRoot CreateWindow(
        MacNotesViewModel? viewModel = null,
        bool enableDevTools = true,
        bool openDevTools = false)
    {
        MacNotesViewModel vm = viewModel ?? new MacNotesViewModel();
        var root = new MacWindowRoot(vm.CurrentTheme)
        {
            CanMinimize = true,
            CanMaximize = true
        };

        root.Content = MountWorkspace(root, vm);

        if (enableDevTools)
        {
            MacDevToolsOverlay devTools = root.EnableDevTools(MacKey.F12);
            if (openDevTools)
                devTools.Open();
        }

        return root;
    }

    /// <summary>
    /// Creates a standalone secondary <see cref="MacWindowRoot"/> for editing and previewing a single
    /// <see cref="NoteDocument"/> independently while staying synchronized with <paramref name="viewModel"/>.
    /// </summary>
    /// <param name="note">The note document to display and edit in the pop-out window.</param>
    /// <param name="viewModel">The shared <see cref="MacNotesViewModel"/> coordinating theme, language, and store updates.</param>
    /// <returns>A standalone configured <see cref="MacWindowRoot"/> hosting the single-note workspace.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="note"/> or <paramref name="viewModel"/> is <see langword="null"/>.</exception>
    public static MacWindowRoot CreatePopoutNoteWindow(NoteDocument note, MacNotesViewModel viewModel)
    {
        if (note == null)
            throw new ArgumentNullException(nameof(note));
        if (viewModel == null)
            throw new ArgumentNullException(nameof(viewModel));

        var popoutRoot = new MacWindowRoot(viewModel.CurrentTheme)
        {
            CanMinimize = true,
            CanMaximize = true
        };

        IDisposable binding = MountPopoutWorkspace(popoutRoot, note, viewModel, out MacElement content);
        popoutRoot.Content = content;
        popoutRoot.EnableDevTools(MacKey.F12);

        popoutRoot.DetachedFromVisualTree += () => binding.Dispose();
        return popoutRoot;
    }

    /// <summary>
    /// Configures <paramref name="root"/> with the MacNotes titlebar, toolbar, folder sidebar, key bindings,
    /// and returns the 3-pane content element for mounting on <see cref="MacWindowRoot.Content"/>.
    /// </summary>
    internal static MacElement MountWorkspace(MacWindowRoot root, MacNotesViewModel vm)
    {
        if (root == null)
            throw new ArgumentNullException(nameof(root));
        if (vm == null)
            throw new ArgumentNullException(nameof(vm));

        root.Theme = vm.CurrentTheme;
        root.Tag = vm;
        root.TitleBar.Title = "MacNotes";

        MacButtonVariant secondaryVariant = ResolveToolbarSecondaryVariant(vm.CurrentTheme);

        // --- Top Unified Titlebar Toolbar ---
        var newButton = new MacPushButton(vm.T("新建", "New"), MacButtonVariant.Primary, ControlSize.Small)
            {
                Icon = MacIconGlyph.Plus,
                Command = vm.NewNoteCommand
            }
            .WithName("MacNotesNewButton")
            .WithAutomationId("macnotes.btn.new");

        var pinButton = new MacPushButton(string.Empty, secondaryVariant, ControlSize.Small)
            {
                Icon = MacIconGlyph.Pin,
                Command = vm.TogglePinCommand
            }
            .WithName("MacNotesPinButton")
            .WithAutomationId("macnotes.btn.pin");

        var deleteButton = new MacPushButton(string.Empty, secondaryVariant, ControlSize.Small)
            {
                Icon = MacIconGlyph.Trash,
                Command = vm.DeleteNoteCommand
            }
            .WithName("MacNotesDeleteButton")
            .WithAutomationId("macnotes.btn.delete");

        var undoButton = new MacPushButton(string.Empty, secondaryVariant, ControlSize.Small)
            {
                Icon = MacIconGlyph.Undo,
                Command = vm.UndoCommand
            }
            .WithName("MacNotesUndoButton")
            .WithAutomationId("macnotes.btn.undo");

        var redoButton = new MacPushButton(string.Empty, secondaryVariant, ControlSize.Small)
            {
                Icon = MacIconGlyph.Redo,
                Command = vm.RedoCommand
            }
            .WithName("MacNotesRedoButton")
            .WithAutomationId("macnotes.btn.redo");

        var previewButton = new MacPushButton(string.Empty, secondaryVariant, ControlSize.Small)
            {
                Icon = MacIconGlyph.SplitHorizontal,
                Command = vm.TogglePreviewCommand
            }
            .WithName("MacNotesPreviewToggle")
            .WithAutomationId("macnotes.btn.preview");

        var themeButton = new MacPushButton(string.Empty, secondaryVariant, ControlSize.Small)
            {
                Icon = vm.IsDarkMode.Value ? MacIconGlyph.Sun : MacIconGlyph.Moon,
                Command = vm.ToggleThemeCommand
            }
            .WithName("MacNotesThemeToggle")
            .WithAutomationId("macnotes.btn.theme");

        var langButton = new MacPushButton(vm.IsChinese ? "EN" : "中", secondaryVariant, ControlSize.Small)
            {
                Command = vm.ToggleLanguageCommand
            }
            .WithName("MacNotesLanguageToggle")
            .WithAutomationId("macnotes.btn.lang");

        var popoutButton = new MacPushButton(string.Empty, secondaryVariant, ControlSize.Small)
            {
                Icon = MacIconGlyph.ExternalLink
            }
            .WithName("MacNotesPopoutButton")
            .WithAutomationId("macnotes.btn.popout");

        var toolbar = new MacToolbar { Spacing = 5f }
            .WithName("MacNotesToolbar")
            .WithAutomationId("macnotes.toolbar")
            .AddItem(newButton)
            .AddItem(pinButton)
            .AddItem(deleteButton)
            .AddDivider()
            .AddItem(undoButton)
            .AddItem(redoButton)
            .AddDivider()
            .AddItem(previewButton)
            .AddItem(themeButton)
            .AddItem(langButton)
            .AddItem(popoutButton);

        root.TitleBar.TrailingContent = toolbar;

        // --- Left Pane: Folder Sidebar with Live Counts + OKLCH Accent / Visual Style Footer ---
        var sidebar = new MacSidebar { Width = SidebarWidth }
            .WithName("MacNotesSidebar")
            .WithAutomationId("macnotes.sidebar.folders");

        var styleToggleButton = new MacPushButton(string.Empty, secondaryVariant, ControlSize.Mini)
            {
                Icon = MacIconGlyph.Sparkles,
                Command = vm.ToggleVisualStyleCommand
            }
            .WithName("MacNotesStyleToggle")
            .WithAutomationId("macnotes.btn.style");

        var accentSwatches = new BrandAccentSwatchStrip(
            BrandAccentPresets,
            vm.BrandAccent.Value,
            color => vm.SetBrandAccent(color));

        var sidebarFooter = new MacStackPanel(MacOrientation.Vertical, 8f)
            .WithPadding(4f, 6f, 4f, 2f)
            .Add(new MacDivider(MacOrientation.Horizontal))
            .Add(accentSwatches)
            .Add(styleToggleButton);

        sidebar.Footer = sidebarFooter;
        root.Sidebar = sidebar;

        // --- Middle Pane (Width = 250f): Folder Header + SearchField + Note ListView ---
        var listHeaderLabel = new MacLabel(string.Empty, MacTypographyRole.Headline)
            {
                FontSize = 14f,
                FontWeight = MacFontWeight.SemiBold
            }
            .WithName("MacNotesFolderHeader")
            .WithAutomationId("macnotes.label.folder");

        var listCountLabel = new MacLabel(string.Empty, MacTypographyRole.Caption1)
            {
                IsSecondary = true,
                TextAlignment = MacTextAlignment.End
            }
            .WithName("MacNotesFolderCount")
            .WithAutomationId("macnotes.label.count");

        var listHeaderRow = new MacDockPanel { LastChildFill = true }
            .Add(listCountLabel, MacDock.Right)
            .Add(listHeaderLabel, MacDock.Left);

        var searchField = new MacSearchField(vm.T("搜索笔记、正文或标签...", "Search title, body, or tags..."))
            {
                Size = ControlSize.Small
            }
            .WithName("MacNotesSearchBox")
            .WithAutomationId("macnotes.input.search");

        var middleTopStack = new MacStackPanel(MacOrientation.Vertical, 8f)
            .WithPadding(0f, 0f, 0f, 8f)
            .Add(listHeaderRow)
            .Add(searchField);

        var noteList = new MacListView
            {
                RowHeight = 56f,
                ShowAlternatingRows = false
            }
            .WithName("MacNotesNoteList")
            .WithAutomationId("macnotes.list.notes");

        var emptyListHint = new MacLabel(string.Empty, MacTypographyRole.Subheadline)
            {
                IsSecondary = true,
                TextAlignment = MacTextAlignment.Center,
                WordWrap = true,
                IsVisible = false
            }
            .WithPadding(8f, 16f, 8f, 8f)
            .WithName("MacNotesEmptyListHint")
            .WithAutomationId("macnotes.label.empty");

        var noteListStack = new MacStackPanel(MacOrientation.Vertical, 4f)
            .Add(noteList)
            .Add(emptyListHint);

        var noteListScroll = new MacScrollViewer
            {
                Content = noteListStack,
                HorizontalScrollEnabled = false,
                VerticalScrollEnabled = true
            }
            .WithName("MacNotesNoteListScroll")
            .WithAutomationId("macnotes.scroll.notes");

        var middleInnerDock = new MacDockPanel { LastChildFill = true }
            .WithPadding(10f, 10f, 10f, 10f)
            .Add(middleTopStack, MacDock.Top)
            .Add(noteListScroll, MacDock.Left);

        var middlePaneBorder = new MacBorder(middleInnerDock)
            {
                Width = NoteListPaneWidth,
                BorderThickness = 0f,
                CornerRadius = MacCornerRadius.Zero,
                ClipToBounds = true
            }
            .WithName("MacNotesListPane")
            .WithAutomationId("macnotes.pane.list");

        var listEditorDivider = new MacDivider(MacOrientation.Vertical);

        // --- Right Pane: Title + Tags Header + Split Editor / Live Preview Workspace ---
        var titleField = new MacTextField(vm.T("输入笔记标题...", "Note title..."))
            {
                Size = ControlSize.Large,
                ShowClearButton = true
            }
            .WithName("MacNotesTitleField")
            .WithAutomationId("macnotes.input.title");

        var restoreButton = new MacPushButton(vm.T("恢复笔记", "Restore"), MacButtonVariant.Secondary, ControlSize.Small)
            {
                Icon = MacIconGlyph.RotateCcw,
                IsVisible = false
            }
            .WithMargin(8f, 0f, 0f, 0f)
            .WithName("MacNotesRestoreButton")
            .WithAutomationId("macnotes.btn.restore");

        var titleRow = new MacDockPanel { LastChildFill = true }
            .Add(restoreButton, MacDock.Right)
            .Add(titleField, MacDock.Left);

        var tagInput = new MacTagInput(
                vm.T("添加标签后按回车...", "Add tag and press Enter..."),
                ControlSize.Small)
            {
                TagColor = MacTagColor.Accent
            }
            .WithName("MacNotesTagInput")
            .WithAutomationId("macnotes.input.tags");

        var editorHeaderStack = new MacStackPanel(MacOrientation.Vertical, 8f)
            .Add(titleRow)
            .Add(tagInput);

        var bodyEditor = new MacCodeEditor
            {
                Language = MacCodeLanguage.Markdown,
                WordWrap = true,
                ShowLineNumbers = true,
                HighlightCurrentLine = true,
                FontSize = 13f,
                Placeholder = vm.T("使用 Markdown 记录你的想法...", "Write your Markdown note here...")
            }
            .WithName("MacNotesBodyEditor")
            .WithAutomationId("macnotes.editor.markdown");

        var editorSplitter = new MacGridSplitter
            {
                ResizeDirection = MacGridResizeDirection.Columns,
                KeyboardIncrement = 16f
            }
            .WithName("MacNotesEditorSplitter")
            .WithAutomationId("macnotes.splitter.editor");

        var markdownPreview = new MacMarkdownView
            {
                AllowSelection = true
            }
            .WithName("MacNotesMarkdownPreview")
            .WithAutomationId("macnotes.preview.markdown");

        var previewFrame = new MacBorder(markdownPreview)
            {
                BorderThickness = 1f,
                CornerRadius = new MacCornerRadius(10f),
                UseSquircle = true,
                ClipToBounds = true
            }
            .WithName("MacNotesPreviewFrame")
            .WithAutomationId("macnotes.frame.preview");

        var editorColDef = new MacColumnDefinition(MacGridLength.Star(1f), minWidth: EditorMinPaneWidth);
        var splitterColDef = new MacColumnDefinition(MacGridLength.Pixels(SplitterTrackWidth));
        var previewColDef = new MacColumnDefinition(MacGridLength.Star(1f), minWidth: EditorMinPaneWidth);

        var splitWorkspaceGrid = new MacGrid
            {
                ColumnSpacing = 0f,
                RowSpacing = 0f
            }
            .WithName("MacNotesEditorGrid")
            .WithAutomationId("macnotes.grid.editor")
            .AddColumn(editorColDef)
            .AddColumn(splitterColDef)
            .AddColumn(previewColDef)
            .AddRow(MacGridLength.Star(1f))
            .Add(bodyEditor, row: 0, col: 0)
            .Add(editorSplitter, row: 0, col: 1)
            .Add(previewFrame, row: 0, col: 2);

        var rightWorkspaceGrid = new MacGrid
            {
                RowSpacing = 10f,
                Padding = new MacThickness(14f, 12f, 14f, 10f)
            }
            .WithName("MacNotesWorkspaceGrid")
            .WithAutomationId("macnotes.grid.workspace")
            .AddColumn(MacGridLength.Star(1f))
            .AddRow(MacGridLength.Auto)
            .AddRow(MacGridLength.Star(1f))
            .Add(editorHeaderStack, row: 0, col: 0)
            .Add(splitWorkspaceGrid, row: 1, col: 0);

        // --- Bottom Footer: Status Bar ---
        var statusBar = new MacStatusBar()
            .WithName("MacNotesStatusBar")
            .WithAutomationId("macnotes.statusbar");

        var folderStatusItem = new MacStatusBarItem(
            id: "folder",
            text: string.Empty,
            alignment: MacStatusBarAlignment.Left,
            icon: MacIconGlyph.Folder);

        var wordCountStatusItem = new MacStatusBarItem(
            id: "words",
            text: string.Empty,
            alignment: MacStatusBarAlignment.Left,
            icon: MacIconGlyph.FileText);

        var feedbackStatusItem = new MacStatusBarItem(
            id: "message",
            text: vm.StatusMessage.Value,
            alignment: MacStatusBarAlignment.Center);

        var saveStatusItem = new MacStatusBarItem(
            id: "save",
            text: string.Empty,
            alignment: MacStatusBarAlignment.Right,
            icon: MacIconGlyph.Save,
            statusDotColor: SavedDotColor,
            isClickable: true,
            onClick: () => vm.FlushAutoSave());

        var versionStatusItem = new MacStatusBarItem(
            id: "version",
            text: $"MacUI.Sharp {MacFrameworkInfo.Version}",
            alignment: MacStatusBarAlignment.Right,
            icon: MacIconGlyph.Sparkles);

        statusBar
            .AddItem(folderStatusItem)
            .AddItem(wordCountStatusItem)
            .AddItem(feedbackStatusItem)
            .AddItem(saveStatusItem)
            .AddItem(versionStatusItem);

        // --- Compose Main Window Shell Content ---
        var workspaceDock = new MacDockPanel { LastChildFill = true }
            .Add(statusBar, MacDock.Bottom)
            .Add(middlePaneBorder, MacDock.Left)
            .Add(listEditorDivider, MacDock.Left)
            .Add(rightWorkspaceGrid, MacDock.Left);

        // --- Re-entrancy Guards & State Synchronization Helpers ---
        bool syncingSidebar = false;
        bool syncingSearch = false;
        bool syncingList = false;
        bool syncingEditor = false;
        bool syncingTags = false;
        string? lastSyncedNoteId = null;

        void UpdateThemeChrome()
        {
            MacTheme theme = vm.CurrentTheme;
            MacButtonVariant secVariant = ResolveToolbarSecondaryVariant(theme);

            middlePaneBorder.Background = new MacSolidBrush(
                theme.IsDark
                    ? theme.SurfaceBackground.WithOpacity(0.92)
                    : theme.SurfaceBackground);

            previewFrame.Background = new MacSolidBrush(
                theme.IsDark
                    ? theme.CardBackground.WithOpacity(0.95)
                    : theme.CardBackground);
            previewFrame.BorderColor = theme.BorderLow;

            NoteDocument? active = vm.SelectedNote;
            bool isPinned = active is { IsPinned: true, IsDeleted: false };
            bool isTrash = active is { IsDeleted: true };

            pinButton.Variant = isPinned ? MacButtonVariant.Primary : secVariant;
            pinButton.Icon = isPinned ? MacIconGlyph.PinOff : MacIconGlyph.Pin;
            deleteButton.Variant = isTrash ? MacButtonVariant.Destructive : secVariant;
            undoButton.Variant = secVariant;
            redoButton.Variant = secVariant;
            previewButton.Variant = vm.ShowSplitPreview.Value ? MacButtonVariant.Primary : secVariant;
            themeButton.Variant = secVariant;
            themeButton.Icon = vm.IsDarkMode.Value ? MacIconGlyph.Sun : MacIconGlyph.Moon;
            langButton.Variant = secVariant;
            popoutButton.Variant = secVariant;
            styleToggleButton.Variant = secVariant;
            accentSwatches.SelectedAccent = vm.BrandAccent.Value;
        }

        void UpdateLocalizedLabelsAndTooltips()
        {
            NoteDocument? active = vm.SelectedNote;
            bool isPinned = active is { IsPinned: true, IsDeleted: false };
            bool isTrash = active is { IsDeleted: true };

            newButton.Text = vm.T("新建", "New");
            newButton.AccessibilityName = vm.T("新建笔记", "New Note");
            newButton.WithTooltip(vm.T("新建 Markdown 笔记", "Create a new Markdown note"), "Ctrl+N");

            pinButton.AccessibilityName = isPinned
                ? vm.T("取消置顶", "Unpin Note")
                : vm.T("置顶笔记", "Pin Note");
            pinButton.WithTooltip(
                isPinned ? vm.T("取消置顶当前笔记", "Unpin active note") : vm.T("将当前笔记置顶到列表顶部", "Pin active note to top"));

            deleteButton.AccessibilityName = isTrash
                ? vm.T("永久删除", "Delete Permanently")
                : vm.T("移至废纸篓", "Move to Trash");
            deleteButton.WithTooltip(
                isTrash ? vm.T("永久删除该笔记", "Permanently delete note") : vm.T("将当前笔记移至废纸篓", "Move active note to Trash"));

            string? nextUndo = vm.UndoHistory.NextUndoDescription;
            undoButton.AccessibilityName = vm.T("撤销", "Undo");
            undoButton.WithTooltip(
                string.IsNullOrEmpty(nextUndo)
                    ? vm.T("撤销上一步更改", "Undo last edit")
                    : vm.T($"撤销：{nextUndo}", $"Undo: {nextUndo}"),
                "Ctrl+Z");

            string? nextRedo = vm.UndoHistory.NextRedoDescription;
            redoButton.AccessibilityName = vm.T("重做", "Redo");
            redoButton.WithTooltip(
                string.IsNullOrEmpty(nextRedo)
                    ? vm.T("重做更改", "Redo edit")
                    : vm.T($"重做：{nextRedo}", $"Redo: {nextRedo}"),
                "Ctrl+Y");

            previewButton.AccessibilityName = vm.T("分栏预览", "Split Preview");
            previewButton.WithTooltip(
                vm.ShowSplitPreview.Value
                    ? vm.T("隐藏实时 Markdown 预览", "Hide live Markdown preview")
                    : vm.T("开启分栏实时 Markdown 预览", "Show split live Markdown preview"),
                "Ctrl+Shift+P");

            themeButton.AccessibilityName = vm.IsDarkMode.Value
                ? vm.T("切换为浅色模式", "Switch to Light Mode")
                : vm.T("切换为深色模式", "Switch to Dark Mode");
            themeButton.WithTooltip(
                vm.IsDarkMode.Value
                    ? vm.T("当前为深色模式，点击切换浅色模式", "Dark Mode active — click for Light Mode")
                    : vm.T("当前为浅色模式，点击切换深色模式", "Light Mode active — click for Dark Mode"));

            langButton.Text = vm.IsChinese ? "EN" : "中";
            langButton.AccessibilityName = vm.T("切换为英文界面", "Switch to Simplified Chinese");
            langButton.WithTooltip(vm.T("切换为 English 界面", "Switch UI language to 简体中文"));

            popoutButton.AccessibilityName = vm.T("独立窗口打开", "Open in Pop-out Window");
            popoutButton.WithTooltip(vm.T("在独立多窗口中打开当前笔记", "Open active note in a secondary window"));

            restoreButton.Text = vm.T("恢复笔记", "Restore");
            restoreButton.AccessibilityName = vm.T("从废纸篓恢复笔记", "Restore note from Trash");
            restoreButton.WithTooltip(vm.T("将此笔记从废纸篓还原到原文件夹", "Restore note back to its folder"));

            styleToggleButton.Text = vm.UseLiquidGlass.Value
                ? vm.T("液态玻璃 · 切换风格", "Liquid Glass · Switch")
                : vm.T("经典 Sequoia · 切换风格", "Sequoia · Switch");
            styleToggleButton.AccessibilityName = vm.T("切换液态玻璃与经典风格", "Toggle Liquid Glass / Classic Sequoia style");
            styleToggleButton.WithTooltip(vm.T("在 macOS 26 液态玻璃与经典 Sequoia 渲染API 外观间切换", "Toggle between Liquid Glass and Classic Sequoia styles"));

            searchField.Placeholder = vm.T("搜索标题、正文或标签...", "Search title, body, or tags...");
            titleField.Placeholder = vm.T("输入笔记标题...", "Note title...");
            tagInput.Placeholder = vm.T("添加标签并按回车...", "Add tag and press Enter...");
            bodyEditor.Placeholder = vm.T("使用 Markdown 记录你的想法...", "Write your Markdown note here...");

            emptyListHint.Text = string.IsNullOrWhiteSpace(vm.SearchQuery.Value)
                ? vm.T("当前文件夹暂无笔记", "No notes in this folder")
                : vm.T("没有匹配搜索条件的笔记", "No notes match your search");
        }

        void SyncSidebarFolders()
        {
            syncingSidebar = true;
            try
            {
                sidebar.ClearItems();
                IReadOnlyList<NoteFolder> folders = vm.Store.Folders;
                string smartSection = vm.T("智能视图", "SMART VIEWS");
                string folderSection = vm.T("文件夹", "FOLDERS");
                string archiveSection = vm.T("回收站", "ARCHIVE");

                for (int i = 0; i < folders.Count; i++)
                {
                    NoteFolder folder = folders[i];
                    string section = string.Equals(folder.Id, NoteStore.TrashFolderId, StringComparison.OrdinalIgnoreCase)
                        ? archiveSection
                        : (folder.IsSystem ? smartSection : folderSection);

                    string title = GetFolderDisplayName(folder, vm.IsChinese);
                    string badge = vm.Store.CountNotesInFolder(folder.Id).ToString(CultureInfo.InvariantCulture);
                    sidebar.AddItem(new MacSidebarItem(folder.Id, title, folder.Icon, Badge: badge, Section: section));
                }

                sidebar.Select(vm.SelectedFolderId.Value);
            }
            finally
            {
                syncingSidebar = false;
            }
        }

        void SyncNoteListAndHeader()
        {
            IReadOnlyList<NoteDocument> notes = vm.VisibleNotes;
            string folderDisplay = GetFolderDisplayNameById(vm.Store, vm.SelectedFolderId.Value, vm.IsChinese);
            listHeaderLabel.Text = folderDisplay;
            listCountLabel.Text = vm.T(
                $"{notes.Count.ToString(CultureInfo.InvariantCulture)} 篇",
                notes.Count == 1 ? "1 note" : $"{notes.Count.ToString(CultureInfo.InvariantCulture)} notes");
            root.TitleBar.Subtitle = $"{folderDisplay} · {listCountLabel.Text}";

            emptyListHint.IsVisible = notes.Count == 0;
            emptyListHint.Text = string.IsNullOrWhiteSpace(vm.SearchQuery.Value)
                ? vm.T("当前文件夹暂无笔记", "No notes in this folder")
                : vm.T("没有匹配搜索条件的笔记", "No notes match your search");

            syncingList = true;
            try
            {
                noteList.ClearItems();
                for (int i = 0; i < notes.Count; i++)
                {
                    NoteDocument note = notes[i];
                    string rawTitle = string.IsNullOrWhiteSpace(note.Title)
                        ? vm.T("未命名笔记", "Untitled Note")
                        : note.Title;
                    string displayTitle = note.IsPinned ? ("\u2605 " + rawTitle) : rawTitle;
                    string excerpt = string.IsNullOrWhiteSpace(note.Excerpt)
                        ? vm.T("空白笔记", "No additional text")
                        : note.Excerpt;
                    string trailing = FormatShortTimestamp(note.UpdatedUtc);
                    MacIconGlyph icon = note.IsDeleted
                        ? MacIconGlyph.Trash
                        : (note.IsPinned ? MacIconGlyph.Pin : MacIconGlyph.FileText);

                    noteList.AddItem(new MacListItem(note.Id, displayTitle, excerpt, trailing, icon));
                }

                string? selectedId = vm.SelectedNoteId.Value;
                if (!string.IsNullOrEmpty(selectedId))
                    noteList.Select(selectedId!);
                else
                    noteList.SelectedIndex = -1;
            }
            finally
            {
                syncingList = false;
            }
        }

        void SyncNoteListSelectionOnly()
        {
            syncingList = true;
            try
            {
                string? selectedId = vm.SelectedNoteId.Value;
                if (string.IsNullOrEmpty(selectedId))
                {
                    noteList.SelectedIndex = -1;
                }
                else if (!string.Equals(noteList.SelectedItem?.Id, selectedId, StringComparison.Ordinal))
                {
                    noteList.Select(selectedId!);
                }
            }
            finally
            {
                syncingList = false;
            }
        }

        void SyncStatusBar()
        {
            NoteDocument? active = vm.SelectedNote;
            string folderDisplay = active is not null
                ? GetFolderDisplayNameById(vm.Store, active.IsDeleted ? NoteStore.TrashFolderId : active.FolderId, vm.IsChinese)
                : GetFolderDisplayNameById(vm.Store, vm.SelectedFolderId.Value, vm.IsChinese);

            int words = active?.WordCount ?? 0;
            int lines = bodyEditor.LineCount;

            folderStatusItem.Text = folderDisplay;
            wordCountStatusItem.Text = active is not null
                ? vm.T(
                    $"{words.ToString(CultureInfo.InvariantCulture)} 字 · {lines.ToString(CultureInfo.InvariantCulture)} 行",
                    $"{words.ToString(CultureInfo.InvariantCulture)} words · {lines.ToString(CultureInfo.InvariantCulture)} lines")
                : vm.T("未选择笔记", "No selection");

            feedbackStatusItem.Text = vm.StatusMessage.Value ?? string.Empty;

            bool unsaved = vm.Store.HasUnsavedChanges;
            saveStatusItem.StatusDotColor = unsaved ? UnsavedDotColor : SavedDotColor;
            saveStatusItem.Text = unsaved
                ? vm.T("待保存", "Unsaved")
                : (vm.Store.LastSavedUtc.HasValue
                    ? vm.T("已自动保存", "Auto-saved")
                    : vm.T("已就绪", "Saved"));
            saveStatusItem.Tooltip = unsaved
                ? vm.T("点击立即将笔记保存到本地 JSON 文件 (Ctrl+S)", "Click to save notes immediately (Ctrl+S)")
                : vm.T("所有笔记更改已同步", "All note changes are up to date");

            versionStatusItem.Text = $"MacUI.Sharp {MacFrameworkInfo.Version}";

            statusBar.InvalidateMeasure();
            statusBar.InvalidateVisual();
        }

        void SyncPreviewContent()
        {
            NoteDocument? active = vm.SelectedNote;
            if (active is null)
            {
                markdownPreview.Markdown = vm.T(
                    "## 未选择笔记\n\n点击顶部工具栏中的 **新建** 按钮，即可开始编写支持实时预览的 Markdown 笔记。",
                    "## No Note Selected\n\nClick **New** in the toolbar to start writing a Markdown note with live preview.");
                return;
            }

            markdownPreview.Markdown = vm.EditorBody.Value ?? string.Empty;
        }

        void SyncSplitPreviewLayout()
        {
            bool showPreview = vm.ShowSplitPreview.Value;
            if (showPreview)
            {
                splitterColDef.Width = MacGridLength.Pixels(SplitterTrackWidth);
                previewColDef.MinWidth = EditorMinPaneWidth;
                previewColDef.Width = MacGridLength.Star(1f);
                editorColDef.Width = MacGridLength.Star(1f);
                editorSplitter.IsVisible = true;
                previewFrame.IsVisible = true;
                markdownPreview.IsVisible = true;
            }
            else
            {
                editorSplitter.IsVisible = false;
                previewFrame.IsVisible = false;
                markdownPreview.IsVisible = false;
                splitterColDef.Width = MacGridLength.Pixels(0f);
                previewColDef.MinWidth = 0f;
                previewColDef.Width = MacGridLength.Pixels(0f);
                editorColDef.Width = MacGridLength.Star(1f);
            }

            UpdateThemeChrome();
            UpdateLocalizedLabelsAndTooltips();
            splitWorkspaceGrid.InvalidateMeasure();
            splitWorkspaceGrid.InvalidateVisual();
        }

        void SyncEditorFromViewModel()
        {
            NoteDocument? active = vm.SelectedNote;
            bool hasNote = active is not null;
            bool isDeleted = active is { IsDeleted: true };
            bool noteChanged = !string.Equals(lastSyncedNoteId, active?.Id, StringComparison.Ordinal);
            lastSyncedNoteId = active?.Id;

            titleField.IsEnabled = hasNote;
            tagInput.IsEnabled = hasNote;
            bodyEditor.IsEnabled = hasNote;
            popoutButton.IsEnabled = hasNote;
            restoreButton.IsVisible = isDeleted;

            string desiredTitle = vm.EditorTitle.Value ?? string.Empty;
            string desiredBody = NormalizeNewLines(vm.EditorBody.Value);

            syncingEditor = true;
            try
            {
                if (!string.Equals(titleField.Text, desiredTitle, StringComparison.Ordinal))
                    titleField.Text = desiredTitle;

                if (!string.Equals(bodyEditor.Text, desiredBody, StringComparison.Ordinal))
                    bodyEditor.Text = desiredBody;
            }
            finally
            {
                syncingEditor = false;
            }

            IReadOnlyList<string> desiredTags = active?.Tags ?? (IReadOnlyList<string>)Array.Empty<string>();
            if (!TagsEqual(tagInput.Tags, desiredTags) || noteChanged)
            {
                syncingTags = true;
                try
                {
                    if (noteChanged)
                        tagInput.InputText = string.Empty;
                    tagInput.Tags = desiredTags;
                }
                finally
                {
                    syncingTags = false;
                }
            }

            SyncPreviewContent();
            UpdateThemeChrome();
            UpdateLocalizedLabelsAndTooltips();
            SyncStatusBar();
        }

        // --- Wire Control -> ViewModel Interactions ---
        sidebar.SelectionChanged += item =>
        {
            if (syncingSidebar)
                return;

            vm.SelectFolder(item.Id);
        };

        searchField.TextChanged += text =>
        {
            if (syncingSearch)
                return;

            vm.SearchQuery.Value = text ?? string.Empty;
        };

        noteList.SelectionChanged += item =>
        {
            if (syncingList)
                return;

            vm.SelectNote(item?.Id);
        };

        titleField.TextChanged += text =>
        {
            if (syncingEditor)
                return;

            vm.UpdateActiveNoteTitle(text ?? string.Empty);
        };

        bodyEditor.TextChanged += text =>
        {
            if (syncingEditor)
                return;

            vm.UpdateActiveNoteBody(text ?? string.Empty);
            SyncPreviewContent();
            SyncStatusBar();
        };

        tagInput.TagsChanged += tags =>
        {
            if (syncingTags)
                return;

            vm.SetActiveNoteTags(tags);
        };

        restoreButton.Clicked += () => vm.RestoreActiveNote();

        popoutButton.Clicked += () =>
        {
            NoteDocument? active = vm.SelectedNote;
            if (active is null)
                return;

            if (MacWindowManager.Host == null && MacUIContext.Host == null)
            {
                vm.StatusMessage.Value = vm.T(
                    "弹出独立窗口需要已绑定的桌面窗口宿主",
                    "Pop-out window requires an active desktop window host");
                return;
            }

            string popoutTitle = string.IsNullOrWhiteSpace(active.Title)
                ? vm.T("未命名笔记", "Untitled Note")
                : active.Title;

            var popoutOptions = new MacWindowOptions
            {
                Title = popoutTitle,
                Width = 860,
                Height = 620,
                MinWidth = 560,
                MinHeight = 400,
                BorderlessCustomChrome = true,
                Resizable = true,
                StartCentered = true,
                TitleBarHeight = (int)MacTitleBar.DefaultHeight
            };

            IDisposable? popoutBinding = null;
            MacManagedWindow managed = MacWindowManager.Open(
                popoutOptions,
                popoutRoot =>
                {
                    popoutBinding = MountPopoutWorkspace(popoutRoot, active, vm, out MacElement popoutContent);
                    popoutRoot.EnableDevTools(MacKey.F12);
                    return popoutContent;
                },
                owner: root,
                modal: false,
                configure: (popoutRoot, popoutWindow) =>
                {
                    if (popoutWindow is IWindowTitleBarThemeCapability themed)
                    {
                        themed.SetDarkTitleBarHint(popoutRoot.Theme.IsDark);
                        popoutRoot.ThemeChanged += t => themed.SetDarkTitleBarHint(t.IsDark);
                    }
                });

            if (popoutBinding != null)
                managed.AddBinding(popoutBinding);

            vm.StatusMessage.Value = vm.T(
                $"已在独立窗口打开「{popoutTitle}」",
                $"Opened \"{popoutTitle}\" in a pop-out window");
        };

        // --- Wire Keyboard Shortcuts via InputBindings ---
        root
            .WithKeyBinding(new MacKeyGesture(MacKey.N, MacKeyModifiers.Control), vm.NewNoteCommand)
            .WithKeyBinding(new MacKeyGesture(MacKey.S, MacKeyModifiers.Control), vm.SaveNowCommand)
            .WithKeyBinding(new MacKeyGesture(MacKey.P, MacKeyModifiers.Control | MacKeyModifiers.Shift), vm.TogglePreviewCommand)
            .WithKeyBinding(new MacKeyGesture(MacKey.F, MacKeyModifiers.Control), () => root.FocusManager.SetFocus(searchField));

        // --- Wire ViewModel -> View Reactive Sync ---
        vm.ThemeChanged += () =>
        {
            root.Theme = vm.CurrentTheme;
            UpdateThemeChrome();
            UpdateLocalizedLabelsAndTooltips();
            SyncStatusBar();
        };

        vm.LanguageChanged += () =>
        {
            SyncSidebarFolders();
            SyncNoteListAndHeader();
            SyncPreviewContent();
            UpdateLocalizedLabelsAndTooltips();
            SyncStatusBar();
        };

        vm.NotesListChanged += () =>
        {
            SyncSidebarFolders();
            SyncNoteListAndHeader();
            SyncStatusBar();
        };

        vm.ActiveNoteChanged += () =>
        {
            SyncEditorFromViewModel();
            SyncNoteListSelectionOnly();
        };

        vm.UndoHistory.HistoryChanged += () =>
        {
            UpdateLocalizedLabelsAndTooltips();
        };

        vm.Store.Saved += _ =>
        {
            SyncStatusBar();
        };

        vm.SearchQuery.Subscribe(query =>
        {
            if (syncingSearch)
                return;

            string desired = query ?? string.Empty;
            if (string.Equals(searchField.Text, desired, StringComparison.Ordinal))
                return;

            syncingSearch = true;
            try
            {
                searchField.Text = desired;
            }
            finally
            {
                syncingSearch = false;
            }
        }, emitInitial: false);

        vm.EditorTitle.Subscribe(_ =>
        {
            if (syncingEditor)
                return;

            string desired = vm.EditorTitle.Value ?? string.Empty;
            if (!string.Equals(titleField.Text, desired, StringComparison.Ordinal))
            {
                syncingEditor = true;
                try
                {
                    titleField.Text = desired;
                }
                finally
                {
                    syncingEditor = false;
                }
            }

            SyncStatusBar();
        }, emitInitial: false);

        vm.EditorBody.Subscribe(_ =>
        {
            if (syncingEditor)
                return;

            string desired = NormalizeNewLines(vm.EditorBody.Value);
            if (!string.Equals(bodyEditor.Text, desired, StringComparison.Ordinal))
            {
                syncingEditor = true;
                try
                {
                    bodyEditor.Text = desired;
                }
                finally
                {
                    syncingEditor = false;
                }
            }

            SyncPreviewContent();
            SyncStatusBar();
        }, emitInitial: false);

        vm.ShowSplitPreview.Subscribe(_ => SyncSplitPreviewLayout(), emitInitial: false);
        vm.StatusMessage.Subscribe(_ => SyncStatusBar(), emitInitial: false);

        // --- Perform Initial Full View Synchronization ---
        SyncSidebarFolders();
        SyncNoteListAndHeader();
        SyncEditorFromViewModel();
        SyncSplitPreviewLayout();

        return workspaceDock;
    }

    private static IDisposable MountPopoutWorkspace(
        MacWindowRoot popoutRoot,
        NoteDocument note,
        MacNotesViewModel viewModel,
        out MacElement content)
    {
        popoutRoot.Theme = viewModel.CurrentTheme;
        popoutRoot.Tag = note;

        bool showSplitPreview = true;
        bool syncingPopout = false;
        bool syncingPopoutTags = false;

        MacButtonVariant secVariant = ResolveToolbarSecondaryVariant(viewModel.CurrentTheme);

        var pinButton = new MacPushButton(string.Empty, secVariant, ControlSize.Small)
            {
                Icon = note.IsPinned ? MacIconGlyph.PinOff : MacIconGlyph.Pin
            }
            .WithName("MacNotesPopoutPinButton")
            .WithAutomationId("macnotes.popout.btn.pin");

        var previewButton = new MacPushButton(string.Empty, MacButtonVariant.Primary, ControlSize.Small)
            {
                Icon = MacIconGlyph.SplitHorizontal
            }
            .WithName("MacNotesPopoutPreviewToggle")
            .WithAutomationId("macnotes.popout.btn.preview");

        var saveButton = new MacPushButton(string.Empty, secVariant, ControlSize.Small)
            {
                Icon = MacIconGlyph.Save,
                Command = viewModel.SaveNowCommand
            }
            .WithName("MacNotesPopoutSaveButton")
            .WithAutomationId("macnotes.popout.btn.save");

        var popoutToolbar = new MacToolbar { Spacing = 6f }
            .WithName("MacNotesPopoutToolbar")
            .WithAutomationId("macnotes.popout.toolbar")
            .AddItem(pinButton)
            .AddItem(previewButton)
            .AddItem(saveButton);

        popoutRoot.TitleBar.TrailingContent = popoutToolbar;

        var titleField = new MacTextField(viewModel.T("输入笔记标题...", "Note title..."))
            {
                Size = ControlSize.Large,
                ShowClearButton = true,
                Text = note.Title ?? string.Empty
            }
            .WithName("MacNotesPopoutTitleField")
            .WithAutomationId("macnotes.popout.input.title");

        var tagInput = new MacTagInput(
                viewModel.T("添加标签并按回车...", "Add tag and press Enter..."),
                ControlSize.Small)
            {
                TagColor = MacTagColor.Accent,
                Tags = note.Tags ?? new List<string>()
            }
            .WithName("MacNotesPopoutTagInput")
            .WithAutomationId("macnotes.popout.input.tags");

        var headerStack = new MacStackPanel(MacOrientation.Vertical, 8f)
            .Add(titleField)
            .Add(tagInput);

        var bodyEditor = new MacCodeEditor
            {
                Language = MacCodeLanguage.Markdown,
                WordWrap = true,
                ShowLineNumbers = true,
                HighlightCurrentLine = true,
                FontSize = 13f,
                Text = note.MarkdownBody ?? string.Empty
            }
            .WithName("MacNotesPopoutBodyEditor")
            .WithAutomationId("macnotes.popout.editor.markdown");

        var splitter = new MacGridSplitter
            {
                ResizeDirection = MacGridResizeDirection.Columns,
                KeyboardIncrement = 16f
            }
            .WithName("MacNotesPopoutSplitter")
            .WithAutomationId("macnotes.popout.splitter");

        var previewView = new MacMarkdownView(note.MarkdownBody ?? string.Empty)
            {
                AllowSelection = true
            }
            .WithName("MacNotesPopoutMarkdownPreview")
            .WithAutomationId("macnotes.popout.preview.markdown");

        var previewFrame = new MacBorder(previewView)
            {
                BorderThickness = 1f,
                CornerRadius = new MacCornerRadius(10f),
                UseSquircle = true,
                ClipToBounds = true
            };

        var editorCol = new MacColumnDefinition(MacGridLength.Star(1f), minWidth: 180f);
        var splitterCol = new MacColumnDefinition(MacGridLength.Pixels(SplitterTrackWidth));
        var previewCol = new MacColumnDefinition(MacGridLength.Star(1f), minWidth: 180f);

        var splitGrid = new MacGrid()
            .AddColumn(editorCol)
            .AddColumn(splitterCol)
            .AddColumn(previewCol)
            .AddRow(MacGridLength.Star(1f))
            .Add(bodyEditor, row: 0, col: 0)
            .Add(splitter, row: 0, col: 1)
            .Add(previewFrame, row: 0, col: 2);

        var mainGrid = new MacGrid
            {
                RowSpacing = 10f,
                Padding = new MacThickness(14f, 12f, 14f, 10f)
            }
            .AddColumn(MacGridLength.Star(1f))
            .AddRow(MacGridLength.Auto)
            .AddRow(MacGridLength.Star(1f))
            .Add(headerStack, row: 0, col: 0)
            .Add(splitGrid, row: 1, col: 0);

        var statusBar = new MacStatusBar()
            .WithName("MacNotesPopoutStatusBar")
            .WithAutomationId("macnotes.popout.statusbar");

        var wordsItem = new MacStatusBarItem(
            id: "words",
            text: string.Empty,
            alignment: MacStatusBarAlignment.Left,
            icon: MacIconGlyph.FileText);

        var saveItem = new MacStatusBarItem(
            id: "save",
            text: string.Empty,
            alignment: MacStatusBarAlignment.Right,
            icon: MacIconGlyph.Save,
            statusDotColor: SavedDotColor,
            isClickable: true,
            onClick: () => viewModel.FlushAutoSave());

        var versionItem = new MacStatusBarItem(
            id: "version",
            text: $"MacUI.Sharp {MacFrameworkInfo.Version}",
            alignment: MacStatusBarAlignment.Right,
            icon: MacIconGlyph.Sparkles);

        statusBar
            .AddItem(wordsItem)
            .AddItem(saveItem)
            .AddItem(versionItem);

        void SyncPopoutChrome()
        {
            MacTheme theme = viewModel.CurrentTheme;
            MacButtonVariant sv = ResolveToolbarSecondaryVariant(theme);

            previewFrame.Background = new MacSolidBrush(
                theme.IsDark ? theme.CardBackground.WithOpacity(0.95) : theme.CardBackground);
            previewFrame.BorderColor = theme.BorderLow;

            pinButton.Variant = note.IsPinned && !note.IsDeleted ? MacButtonVariant.Primary : sv;
            pinButton.Icon = note.IsPinned ? MacIconGlyph.PinOff : MacIconGlyph.Pin;
            pinButton.IsEnabled = !note.IsDeleted;
            previewButton.Variant = showSplitPreview ? MacButtonVariant.Primary : sv;
            saveButton.Variant = sv;
        }

        void SyncPopoutLabelsAndStatus()
        {
            string displayTitle = string.IsNullOrWhiteSpace(note.Title)
                ? viewModel.T("未命名笔记", "Untitled Note")
                : note.Title!;
            popoutRoot.TitleBar.Title = displayTitle;
            popoutRoot.TitleBar.Subtitle = viewModel.T("独立编辑窗口 · MacNotes", "Pop-out Window · MacNotes");

            pinButton.AccessibilityName = note.IsPinned
                ? viewModel.T("取消置顶", "Unpin Note")
                : viewModel.T("置顶笔记", "Pin Note");
            pinButton.WithTooltip(
                note.IsPinned ? viewModel.T("取消置顶此笔记", "Unpin this note") : viewModel.T("置顶此笔记", "Pin this note"));

            previewButton.AccessibilityName = viewModel.T("分栏预览", "Split Preview");
            previewButton.WithTooltip(
                showSplitPreview
                    ? viewModel.T("隐藏实时 Markdown 预览", "Hide live Markdown preview")
                    : viewModel.T("显示实时 Markdown 预览", "Show live Markdown preview"));

            saveButton.AccessibilityName = viewModel.T("立即保存", "Save Now");
            saveButton.WithTooltip(viewModel.T("保存全部笔记到本地 JSON 文件", "Save all notes to JSON"), "Ctrl+S");

            titleField.Placeholder = viewModel.T("输入笔记标题...", "Note title...");
            tagInput.Placeholder = viewModel.T("添加标签并按回车...", "Add tag and press Enter...");
            bodyEditor.Placeholder = viewModel.T("使用 Markdown 记录你的想法...", "Write your Markdown note here...");

            int words = note.WordCount;
            wordsItem.Text = viewModel.T(
                $"{words.ToString(CultureInfo.InvariantCulture)} 字 · {bodyEditor.LineCount.ToString(CultureInfo.InvariantCulture)} 行",
                $"{words.ToString(CultureInfo.InvariantCulture)} words · {bodyEditor.LineCount.ToString(CultureInfo.InvariantCulture)} lines");

            bool unsaved = viewModel.Store.HasUnsavedChanges;
            saveItem.StatusDotColor = unsaved ? UnsavedDotColor : SavedDotColor;
            saveItem.Text = unsaved ? viewModel.T("待保存", "Unsaved") : viewModel.T("已保存", "Saved");

            statusBar.InvalidateMeasure();
            statusBar.InvalidateVisual();
        }

        void SyncPopoutFromModel()
        {
            NoteDocument latest = viewModel.Store.FindById(note.Id) ?? note;

            syncingPopout = true;
            try
            {
                string desiredTitle = latest.Title ?? string.Empty;
                if (!string.Equals(titleField.Text, desiredTitle, StringComparison.Ordinal))
                    titleField.Text = desiredTitle;

                string desiredBody = NormalizeNewLines(latest.MarkdownBody);
                if (!string.Equals(bodyEditor.Text, desiredBody, StringComparison.Ordinal))
                    bodyEditor.Text = desiredBody;

                previewView.Markdown = latest.MarkdownBody ?? string.Empty;
            }
            finally
            {
                syncingPopout = false;
            }

            IReadOnlyList<string> desiredTags = latest.Tags ?? (IReadOnlyList<string>)Array.Empty<string>();
            if (!TagsEqual(tagInput.Tags, desiredTags))
            {
                syncingPopoutTags = true;
                try
                {
                    tagInput.Tags = desiredTags;
                }
                finally
                {
                    syncingPopoutTags = false;
                }
            }

            SyncPopoutChrome();
            SyncPopoutLabelsAndStatus();
        }

        void ApplyPopoutSplitLayout()
        {
            if (showSplitPreview)
            {
                splitterCol.Width = MacGridLength.Pixels(SplitterTrackWidth);
                previewCol.MinWidth = 180f;
                previewCol.Width = MacGridLength.Star(1f);
                editorCol.Width = MacGridLength.Star(1f);
                splitter.IsVisible = true;
                previewFrame.IsVisible = true;
                previewView.IsVisible = true;
            }
            else
            {
                splitter.IsVisible = false;
                previewFrame.IsVisible = false;
                previewView.IsVisible = false;
                splitterCol.Width = MacGridLength.Pixels(0f);
                previewCol.MinWidth = 0f;
                previewCol.Width = MacGridLength.Pixels(0f);
                editorCol.Width = MacGridLength.Star(1f);
            }

            SyncPopoutChrome();
            SyncPopoutLabelsAndStatus();
            splitGrid.InvalidateMeasure();
            splitGrid.InvalidateVisual();
        }

        titleField.TextChanged += text =>
        {
            if (syncingPopout)
                return;

            string updated = text ?? string.Empty;
            if (string.Equals(viewModel.SelectedNoteId.Value, note.Id, StringComparison.Ordinal))
            {
                viewModel.UpdateActiveNoteTitle(updated);
            }
            else
            {
                note.Title = updated;
                note.UpdatedUtc = DateTime.UtcNow;
                viewModel.Store.MarkDirty();
            }

            SyncPopoutLabelsAndStatus();
        };

        bodyEditor.TextChanged += text =>
        {
            if (syncingPopout)
                return;

            string updated = text ?? string.Empty;
            if (string.Equals(viewModel.SelectedNoteId.Value, note.Id, StringComparison.Ordinal))
            {
                viewModel.UpdateActiveNoteBody(updated);
            }
            else
            {
                note.MarkdownBody = updated;
                note.UpdatedUtc = DateTime.UtcNow;
                viewModel.Store.MarkDirty();
            }

            previewView.Markdown = updated;
            SyncPopoutLabelsAndStatus();
        };

        tagInput.TagsChanged += tags =>
        {
            if (syncingPopoutTags)
                return;

            if (string.Equals(viewModel.SelectedNoteId.Value, note.Id, StringComparison.Ordinal))
            {
                viewModel.SetActiveNoteTags(tags);
            }
            else
            {
                note.Tags = new List<string>(tags);
                note.UpdatedUtc = DateTime.UtcNow;
                viewModel.Store.MarkDirty();
            }

            SyncPopoutLabelsAndStatus();
        };

        pinButton.Clicked += () =>
        {
            if (string.Equals(viewModel.SelectedNoteId.Value, note.Id, StringComparison.Ordinal))
            {
                viewModel.TogglePinActiveNote();
            }
            else
            {
                viewModel.Store.TogglePin(note.Id);
            }

            SyncPopoutChrome();
            SyncPopoutLabelsAndStatus();
        };

        previewButton.Clicked += () =>
        {
            showSplitPreview = !showSplitPreview;
            ApplyPopoutSplitLayout();
        };

        Action onThemeChanged = () =>
        {
            popoutRoot.Theme = viewModel.CurrentTheme;
            SyncPopoutChrome();
            SyncPopoutLabelsAndStatus();
        };

        Action onLanguageChanged = () =>
        {
            SyncPopoutLabelsAndStatus();
        };

        Action onModelUpdated = () =>
        {
            SyncPopoutFromModel();
        };

        Action<string?> onStoreSaved = _ =>
        {
            SyncPopoutLabelsAndStatus();
        };

        viewModel.ThemeChanged += onThemeChanged;
        viewModel.LanguageChanged += onLanguageChanged;
        viewModel.NotesListChanged += onModelUpdated;
        viewModel.ActiveNoteChanged += onModelUpdated;
        viewModel.Store.Saved += onStoreSaved;

        popoutRoot.WithKeyBinding(new MacKeyGesture(MacKey.S, MacKeyModifiers.Control), viewModel.SaveNowCommand);

        SyncPopoutChrome();
        SyncPopoutLabelsAndStatus();

        content = new MacDockPanel { LastChildFill = true }
            .Add(statusBar, MacDock.Bottom)
            .Add(mainGrid, MacDock.Left);

        return new CallbackDisposable(() =>
        {
            viewModel.ThemeChanged -= onThemeChanged;
            viewModel.LanguageChanged -= onLanguageChanged;
            viewModel.NotesListChanged -= onModelUpdated;
            viewModel.ActiveNoteChanged -= onModelUpdated;
            viewModel.Store.Saved -= onStoreSaved;
        });
    }

    private static MacButtonVariant ResolveToolbarSecondaryVariant(MacTheme theme) =>
        theme.IsLiquidGlass ? MacButtonVariant.Glass : MacButtonVariant.Secondary;

    private static string GetFolderDisplayName(NoteFolder folder, bool isChinese)
    {
        if (isChinese && !string.IsNullOrWhiteSpace(folder.ChineseName))
            return folder.ChineseName;

        return string.IsNullOrWhiteSpace(folder.Name) ? folder.Id : folder.Name;
    }

    private static string GetFolderDisplayNameById(NoteStore store, string? folderId, bool isChinese)
    {
        if (!string.IsNullOrWhiteSpace(folderId))
        {
            IReadOnlyList<NoteFolder> folders = store.Folders;
            for (int i = 0; i < folders.Count; i++)
            {
                if (string.Equals(folders[i].Id, folderId, StringComparison.OrdinalIgnoreCase))
                    return GetFolderDisplayName(folders[i], isChinese);
            }
        }

        return isChinese ? "全部笔记" : "All Notes";
    }

    private static string FormatShortTimestamp(DateTime utc)
    {
        DateTime local = utc.Kind == DateTimeKind.Utc ? utc.ToLocalTime() : utc;
        return local.Date == DateTime.Now.Date
            ? local.ToString("HH:mm", CultureInfo.InvariantCulture)
            : local.ToString("MM/dd", CultureInfo.InvariantCulture);
    }

    private static string NormalizeNewLines(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        return text!.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    private static bool TagsEqual(IReadOnlyList<string> left, IReadOnlyList<string> right)
    {
        if (left.Count != right.Count)
            return false;

        for (int i = 0; i < left.Count; i++)
        {
            if (!string.Equals(left[i], right[i], StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private sealed class CallbackDisposable : IDisposable
    {
        private Action? _onDispose;

        public CallbackDisposable(Action onDispose)
        {
            _onDispose = onDispose;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _onDispose, null)?.Invoke();
        }
    }

    private sealed class BrandAccentSwatchStrip : MacElement
    {
        private const float SwatchDiameter = 15f;
        private const float SwatchGap = 9f;

        private readonly MacColor[] _presets;
        private readonly Action<MacColor> _onSelected;
        private MacColor _selectedAccent;
        private int _hoveredIndex = -1;

        public BrandAccentSwatchStrip(MacColor[] presets, MacColor initialAccent, Action<MacColor> onSelected)
        {
            _presets = presets;
            _selectedAccent = initialAccent;
            _onSelected = onSelected;
            IsFocusable = true;
            Cursor = MacCursorType.Hand;
            Height = 24f;
            Name = "MacNotesBrandAccentStrip";
            AutomationId = "macnotes.picker.accent";
        }

        public MacColor SelectedAccent
        {
            get => _selectedAccent;
            set
            {
                if (_selectedAccent == value)
                    return;

                _selectedAccent = value;
                InvalidateVisual();
            }
        }

        public override MacAccessibilityRole GetAccessibilityRole() => MacAccessibilityRole.Group;

        public override string GetAccessibilityName() => "Brand Accent Palette";

        protected override MacSize MeasureOverride(MacSize availableSize)
        {
            float neededW = _presets.Length * SwatchDiameter + Math.Max(0, _presets.Length - 1) * SwatchGap + 8f;
            float w = float.IsInfinity(availableSize.Width) ? neededW : Math.Max(neededW, availableSize.Width);
            return new MacSize(w, 24f);
        }

        public override void OnPointerMoved(MacPointerEventArgs e)
        {
            int idx = HitTestSwatch(e.Position);
            Cursor = idx >= 0 ? MacCursorType.Hand : MacCursorType.Arrow;
            if (_hoveredIndex != idx)
            {
                _hoveredIndex = idx;
                InvalidateVisual();
            }
        }

        public override void OnPointerExited(MacPointerEventArgs e)
        {
            if (_hoveredIndex != -1)
            {
                _hoveredIndex = -1;
                InvalidateVisual();
            }
            Cursor = MacCursorType.Arrow;
        }

        public override void OnPointerPressed(MacPointerEventArgs e)
        {
            if (e.Button != MacPointerButton.Left || !IsEnabled)
                return;

            int idx = HitTestSwatch(e.Position);
            if (idx >= 0)
            {
                SelectedAccent = _presets[idx];
                _onSelected(_presets[idx]);
                e.Handled = true;
            }
        }

        protected override void OnRender(IMacCanvas canvas)
        {
            if (Bounds.IsEmpty || _presets.Length == 0)
                return;

            MacTheme theme = EffectiveTheme;
            float totalW = _presets.Length * SwatchDiameter + (_presets.Length - 1) * SwatchGap;
            float startX = Bounds.X + Math.Max(0f, (Bounds.Width - totalW) * 0.5f);
            float y = Bounds.Y + (Bounds.Height - SwatchDiameter) * 0.5f;

            for (int i = 0; i < _presets.Length; i++)
            {
                MacColor color = _presets[i];
                var rect = new MacRect(startX + i * (SwatchDiameter + SwatchGap), y, SwatchDiameter, SwatchDiameter);
                bool selected = color == _selectedAccent;
                bool hovered = i == _hoveredIndex;

                if (selected)
                {
                    MacRect halo = rect.Inflate(2.5f, 2.5f);
                    canvas.DrawEllipse(halo, fill: null, stroke: ApplyElementOpacity(theme.AccentColor), strokeWidth: 1.5f);
                }
                else if (hovered)
                {
                    MacRect halo = rect.Inflate(2f, 2f);
                    canvas.DrawEllipse(halo, fill: null, stroke: ApplyElementOpacity(theme.BorderMid), strokeWidth: 1f);
                }

                canvas.DrawEllipse(rect, new MacSolidBrush(ApplyElementOpacity(color)));
            }
        }

        private int HitTestSwatch(MacPoint point)
        {
            float totalW = _presets.Length * SwatchDiameter + (_presets.Length - 1) * SwatchGap;
            float startX = Bounds.X + Math.Max(0f, (Bounds.Width - totalW) * 0.5f);
            float y = Bounds.Y + (Bounds.Height - SwatchDiameter) * 0.5f;

            for (int i = 0; i < _presets.Length; i++)
            {
                var hitRect = new MacRect(startX + i * (SwatchDiameter + SwatchGap), y, SwatchDiameter, SwatchDiameter)
                    .Inflate(3f, 3f);
                if (hitRect.Contains(point))
                    return i;
            }

            return -1;
        }
    }
}
