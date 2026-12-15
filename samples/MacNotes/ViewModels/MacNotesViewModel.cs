using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using MacNotes.Models;
using MacNotes.Services;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Core;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;

namespace MacNotes.ViewModels;

/// <summary>
/// Pure MVVM ViewModel coordinating MacNotes folder filtering, live search, Markdown note editing,
/// coalescing undo/redo history, custom OKLCH theme generation, bilingual localization, and auto-save persistence.
/// </summary>
public sealed class MacNotesViewModel : MacBindableObject, IDisposable
{
    private static readonly MacColor DefaultBrandAccent = MacColor.FromHex("#0A84FF");
    private static readonly TimeSpan TitleEditCoalesceWindow = TimeSpan.FromSeconds(1.5);

    private readonly List<IDisposable> _subscriptions = new(10);

    private IReadOnlyList<NoteDocument> _visibleNotes;
    private MacTheme _currentTheme;
    private int _storeChangeSuppressionDepth;
    private bool _syncingFolder;
    private bool _syncingSearch;
    private bool _syncingEditor;
    private bool _togglingLanguage;
    private bool _disposed;

    private IMacUndoableAction? _pendingCoalesceAction;
    private TitleEditState? _pendingCoalesceState;

    /// <summary>
    /// Initializes a new <see cref="MacNotesViewModel"/> backed by <paramref name="store"/>,
    /// or a pre-seeded sample store created via <see cref="NoteStore.CreateSampleStore"/> when <see langword="null"/>.
    /// </summary>
    /// <param name="store">Optional note store instance to bind to this ViewModel.</param>
    public MacNotesViewModel(NoteStore? store = null)
    {
        Store = store ?? NoteStore.CreateSampleStore();
        UndoHistory = new MacUndoHistory();

        SelectedFolderId = new MacObservableProperty<string>(NoteStore.AllFolderId);
        SearchQuery = new MacObservableProperty<string>(string.Empty);
        SelectedNoteId = new MacObservableProperty<string?>(null);
        EditorTitle = new MacObservableProperty<string>(string.Empty);
        EditorBody = new MacObservableProperty<string>(string.Empty);
        ShowSplitPreview = new MacObservableProperty<bool>(true);
        IsDarkMode = new MacObservableProperty<bool>(false);
        UseLiquidGlass = new MacObservableProperty<bool>(true);
        BrandAccent = new MacObservableProperty<MacColor>(DefaultBrandAccent);
        StatusMessage = new MacObservableProperty<string>(T("就绪", "Ready"));

        _currentTheme = BuildTheme();
        _visibleNotes = Store.QueryNotes(SelectedFolderId.Value, SearchQuery.Value);

        if (_visibleNotes.Count > 0)
        {
            NoteDocument initialNote = _visibleNotes[0];
            SelectedNoteId.Value = initialNote.Id;
            EditorTitle.Value = initialNote.Title;
            EditorBody.Value = initialNote.MarkdownBody;
        }

        NewNoteCommand = new MacRelayCommand(() => _ = CreateNewNote());
        DeleteNoteCommand = new MacRelayCommand(DeleteActiveNote, () => SelectedNote is not null);
        TogglePinCommand = new MacRelayCommand(TogglePinActiveNote, () => SelectedNote is { IsDeleted: false });
        TogglePreviewCommand = new MacRelayCommand(() => ShowSplitPreview.Value = !ShowSplitPreview.Value);
        ToggleThemeCommand = new MacRelayCommand(ToggleTheme);
        ToggleVisualStyleCommand = new MacRelayCommand(ToggleVisualStyle);
        ToggleLanguageCommand = new MacRelayCommand(ToggleLanguage);
        UndoCommand = UndoHistory.UndoCommand as MacRelayCommand
            ?? new MacRelayCommand(() => _ = UndoHistory.Undo(), () => UndoHistory.CanUndo);
        RedoCommand = UndoHistory.RedoCommand as MacRelayCommand
            ?? new MacRelayCommand(() => _ = UndoHistory.Redo(), () => UndoHistory.CanRedo);
        SaveNowCommand = new MacRelayCommand(() => _ = FlushAutoSave());

        WireReactiveSubscriptions();
    }

    /// <summary>
    /// Gets the backing <see cref="NoteStore"/> managing folders, notes, querying, and JSON persistence.
    /// </summary>
    public NoteStore Store { get; }

    /// <summary>
    /// Gets the application-level undo/redo history manager for note title, body, and tag edits.
    /// </summary>
    public MacUndoHistory UndoHistory { get; }

    /// <summary>
    /// Gets the currently selected sidebar folder or smart collection identifier.
    /// </summary>
    public MacObservableProperty<string> SelectedFolderId { get; }

    /// <summary>
    /// Gets the active full-text search query applied across note titles, Markdown bodies, and tags.
    /// </summary>
    public MacObservableProperty<string> SearchQuery { get; }

    /// <summary>
    /// Gets the unique identifier of the currently active note, or <see langword="null"/> when none is selected.
    /// </summary>
    public MacObservableProperty<string?> SelectedNoteId { get; }

    /// <summary>
    /// Gets the observable title text bound to the active note editor.
    /// </summary>
    public MacObservableProperty<string> EditorTitle { get; }

    /// <summary>
    /// Gets the observable Markdown body text bound to the active note editor and live preview.
    /// </summary>
    public MacObservableProperty<string> EditorBody { get; }

    /// <summary>
    /// Gets a value indicating whether the split Markdown preview pane is visible.
    /// </summary>
    public MacObservableProperty<bool> ShowSplitPreview { get; }

    /// <summary>
    /// Gets a value indicating whether Dark Mode is currently active.
    /// </summary>
    public MacObservableProperty<bool> IsDarkMode { get; }

    /// <summary>
    /// Gets a value indicating whether the macOS 26 Tahoe Liquid Glass visual style is active
    /// (as opposed to Classic Sequoia).
    /// </summary>
    public MacObservableProperty<bool> UseLiquidGlass { get; }

    /// <summary>
    /// Gets the custom OKLCH brand accent seed color used to build <see cref="CurrentTheme"/>.
    /// </summary>
    public MacObservableProperty<MacColor> BrandAccent { get; }

    /// <summary>
    /// Gets the localized status bar feedback message describing the most recent user action.
    /// </summary>
    public MacObservableProperty<string> StatusMessage { get; }

    /// <summary>
    /// Gets the currently active <see cref="NoteDocument"/> resolved from <see cref="SelectedNoteId"/>,
    /// or <see langword="null"/> when no note is selected.
    /// </summary>
    public NoteDocument? SelectedNote
    {
        get
        {
            string? noteId = SelectedNoteId.Value;
            return string.IsNullOrEmpty(noteId) ? null : Store.FindById(noteId);
        }
    }

    /// <summary>
    /// Gets the filtered and ordered list of notes currently visible for
    /// <see cref="SelectedFolderId"/> and <see cref="SearchQuery"/>.
    /// </summary>
    public IReadOnlyList<NoteDocument> VisibleNotes => _visibleNotes;

    /// <summary>
    /// Gets the active immutable <see cref="MacTheme"/> generated from <see cref="BrandAccent"/>,
    /// <see cref="IsDarkMode"/>, and <see cref="UseLiquidGlass"/>.
    /// </summary>
    public MacTheme CurrentTheme => _currentTheme;

    /// <summary>
    /// Gets a value indicating whether the current <see cref="MacLocalization.Current"/> language is Chinese.
    /// </summary>
    public bool IsChinese => MacLocalization.Current.IsChinese;

    /// <summary>
    /// Gets the command that creates and selects a new Markdown note.
    /// </summary>
    public MacRelayCommand NewNoteCommand { get; }

    /// <summary>
    /// Gets the command that moves the active note to Trash, or permanently removes it when already in Trash.
    /// </summary>
    public MacRelayCommand DeleteNoteCommand { get; }

    /// <summary>
    /// Gets the command that toggles the pinned status of the active note.
    /// </summary>
    public MacRelayCommand TogglePinCommand { get; }

    /// <summary>
    /// Gets the command that toggles the split live Markdown preview pane.
    /// </summary>
    public MacRelayCommand TogglePreviewCommand { get; }

    /// <summary>
    /// Gets the command that toggles between Light and Dark appearance modes.
    /// </summary>
    public MacRelayCommand ToggleThemeCommand { get; }

    /// <summary>
    /// Gets the command that toggles between Liquid Glass and Classic Sequoia visual styles.
    /// </summary>
    public MacRelayCommand ToggleVisualStyleCommand { get; }

    /// <summary>
    /// Gets the command that toggles the live interface language between Simplified Chinese and English.
    /// </summary>
    public MacRelayCommand ToggleLanguageCommand { get; }

    /// <summary>
    /// Gets the undo command backed directly by <see cref="UndoHistory"/>.
    /// </summary>
    public MacRelayCommand UndoCommand { get; }

    /// <summary>
    /// Gets the redo command backed directly by <see cref="UndoHistory"/>.
    /// </summary>
    public MacRelayCommand RedoCommand { get; }

    /// <summary>
    /// Gets the command that immediately flushes unsaved changes via <see cref="FlushAutoSave"/>.
    /// </summary>
    public MacRelayCommand SaveNowCommand { get; }

    /// <summary>
    /// Raised whenever <see cref="VisibleNotes"/> or note metadata displayed in the note list changes.
    /// </summary>
    public event Action? NotesListChanged;

    /// <summary>
    /// Raised whenever the active note selection or active note structural state (tags, pin, undo/redo) changes.
    /// </summary>
    public event Action? ActiveNoteChanged;

    /// <summary>
    /// Raised whenever <see cref="CurrentTheme"/> is rebuilt after mode, visual style, or brand accent changes.
    /// </summary>
    public event Action? ThemeChanged;

    /// <summary>
    /// Raised whenever the active UI language changes via <see cref="ToggleLanguage"/> or <see cref="MacLocalization.Current"/>.
    /// </summary>
    public event Action? LanguageChanged;

    /// <summary>
    /// Switches the active sidebar folder filter and refreshes <see cref="VisibleNotes"/>.
    /// </summary>
    /// <param name="folderId">Target folder or smart collection identifier.</param>
    public void SelectFolder(string folderId)
    {
        string normalized = string.IsNullOrWhiteSpace(folderId) ? NoteStore.AllFolderId : folderId.Trim();
        if (!string.Equals(SelectedFolderId.Value, normalized, StringComparison.Ordinal))
        {
            SelectedFolderId.Value = normalized;
            return;
        }

        RefreshVisibleNotes(ensureValidSelection: true);
    }

    /// <summary>
    /// Selects the note matching <paramref name="noteId"/> (or clears selection when <see langword="null"/> or not found)
    /// and synchronizes <see cref="EditorTitle"/> and <see cref="EditorBody"/>.
    /// </summary>
    /// <param name="noteId">Target note identifier, or <see langword="null"/> to clear selection.</param>
    public void SelectNote(string? noteId)
    {
        string? resolvedId = null;
        if (!string.IsNullOrWhiteSpace(noteId))
        {
            NoteDocument? found = Store.FindById(noteId);
            if (found is not null)
                resolvedId = found.Id;
        }

        if (!string.Equals(SelectedNoteId.Value, resolvedId, StringComparison.Ordinal))
        {
            SelectedNoteId.Value = resolvedId;
            return;
        }

        SyncEditorFromSelectedNote();
        NotifyNoteActionCommandsCanExecuteChanged();
        OnPropertyChanged(nameof(SelectedNote));
        ActiveNoteChanged?.Invoke();
    }

    /// <summary>
    /// Updates the active note's <see cref="NoteDocument.Title"/> and <see cref="NoteDocument.UpdatedUtc"/>,
    /// records a coalescable <see cref="MacDelegateUndoAction"/> on <see cref="UndoHistory"/>,
    /// and marks <see cref="Store"/> dirty.
    /// </summary>
    /// <param name="newTitle">The updated title text.</param>
    public void UpdateActiveNoteTitle(string newTitle)
    {
        if (_syncingEditor || UndoHistory.IsExecutingHistory)
            return;

        NoteDocument? note = SelectedNote;
        if (note is null)
            return;

        string normalized = newTitle ?? string.Empty;
        if (string.Equals(note.Title, normalized, StringComparison.Ordinal))
        {
            SetEditorTitleSilently(normalized);
            return;
        }

        DateTime now = DateTime.UtcNow;
        var state = new TitleEditState(
            noteId: note.Id,
            beforeTitle: note.Title,
            beforeUpdatedUtc: note.UpdatedUtc,
            afterTitle: normalized,
            afterUpdatedUtc: now,
            editedUtc: now);

        var action = new MacDelegateUndoAction(
            description: T("修改标题", "Edit Title"),
            execute: () => ApplyNoteTitle(state.NoteId, state.AfterTitle, state.AfterUpdatedUtc),
            undo: () => ApplyNoteTitle(state.NoteId, state.BeforeTitle, state.BeforeUpdatedUtc),
            tryMerge: next =>
            {
                if (!ReferenceEquals(next, _pendingCoalesceAction) || _pendingCoalesceState is null)
                    return false;

                TitleEditState incoming = _pendingCoalesceState;
                if (!string.Equals(incoming.NoteId, state.NoteId, StringComparison.Ordinal))
                    return false;

                if (incoming.LastEditedUtc - state.LastEditedUtc > TitleEditCoalesceWindow)
                    return false;

                state.AfterTitle = incoming.AfterTitle;
                state.AfterUpdatedUtc = incoming.AfterUpdatedUtc;
                state.LastEditedUtc = incoming.LastEditedUtc;
                return true;
            });

        _pendingCoalesceAction = action;
        _pendingCoalesceState = state;
        try
        {
            UndoHistory.ExecuteAndPush(action);
        }
        finally
        {
            _pendingCoalesceAction = null;
            _pendingCoalesceState = null;
        }
    }

    /// <summary>
    /// Updates the active note's <see cref="NoteDocument.MarkdownBody"/> and <see cref="NoteDocument.UpdatedUtc"/>,
    /// records an undoable <see cref="MacDelegateUndoAction"/> on <see cref="UndoHistory"/>,
    /// and marks <see cref="Store"/> dirty.
    /// </summary>
    /// <param name="newBody">The updated Markdown body text.</param>
    public void UpdateActiveNoteBody(string newBody)
    {
        if (_syncingEditor || UndoHistory.IsExecutingHistory)
            return;

        NoteDocument? note = SelectedNote;
        if (note is null)
            return;

        string normalized = newBody ?? string.Empty;
        if (string.Equals(note.MarkdownBody, normalized, StringComparison.Ordinal))
        {
            SetEditorBodySilently(normalized);
            return;
        }

        string noteId = note.Id;
        string previousBody = note.MarkdownBody;
        DateTime previousUpdatedUtc = note.UpdatedUtc;
        DateTime now = DateTime.UtcNow;

        var action = new MacDelegateUndoAction(
            description: T("编辑正文", "Edit Body"),
            execute: () => ApplyNoteBody(noteId, normalized, now),
            undo: () => ApplyNoteBody(noteId, previousBody, previousUpdatedUtc));

        UndoHistory.ExecuteAndPush(action);
    }

    /// <summary>
    /// Replaces the tag list on the currently active note with normalized, deduplicated tags,
    /// recording an undoable action on <see cref="UndoHistory"/> and marking <see cref="Store"/> dirty.
    /// </summary>
    /// <param name="tags">New sequence of tags to assign to the active note.</param>
    public void SetActiveNoteTags(IReadOnlyList<string> tags)
    {
        if (UndoHistory.IsExecutingHistory)
            return;

        NoteDocument? note = SelectedNote;
        if (note is null)
            return;

        List<string> normalized = NormalizeTags(tags);
        if (TagsSequenceEqual(note.Tags, normalized))
            return;

        string noteId = note.Id;
        List<string> previousTags = note.Tags != null ? new List<string>(note.Tags) : new List<string>();
        DateTime previousUpdatedUtc = note.UpdatedUtc;
        DateTime now = DateTime.UtcNow;

        var action = new MacDelegateUndoAction(
            description: T("更新标签", "Update Tags"),
            execute: () => ApplyNoteTags(noteId, normalized, now),
            undo: () => ApplyNoteTags(noteId, previousTags, previousUpdatedUtc));

        UndoHistory.ExecuteAndPush(action);
        StatusMessage.Value = T("已更新笔记标签", "Updated note tags");
    }

    /// <summary>
    /// Creates a new Markdown note in the current content folder (or default engineering folder when viewing
    /// All Notes or Trash), clears any active search filter so it is immediately visible, and selects it.
    /// </summary>
    /// <returns>The newly created <see cref="NoteDocument"/>.</returns>
    public NoteDocument CreateNewNote()
    {
        string currentFolder = SelectedFolderId.Value;
        string targetFolder = currentFolder;

        if (string.Equals(currentFolder, NoteStore.TrashFolderId, StringComparison.OrdinalIgnoreCase))
        {
            targetFolder = NoteStore.EngineeringFolderId;
            SetSelectedFolderSilently(NoteStore.AllFolderId);
        }
        else if (string.Equals(currentFolder, NoteStore.AllFolderId, StringComparison.OrdinalIgnoreCase))
        {
            targetFolder = NoteStore.EngineeringFolderId;
        }

        if (!string.IsNullOrEmpty(SearchQuery.Value))
            SetSearchQuerySilently(string.Empty);

        string title = T("未命名笔记", "Untitled Note");
        string body = "# " + title + "\n\n";

        NoteDocument created;
        _storeChangeSuppressionDepth++;
        try
        {
            created = Store.CreateNote(targetFolder, title, body);
        }
        finally
        {
            _storeChangeSuppressionDepth--;
        }

        _visibleNotes = Store.QueryNotes(SelectedFolderId.Value, SearchQuery.Value);
        OnPropertyChanged(nameof(VisibleNotes));
        SelectedNoteId.Value = created.Id;
        NotesListChanged?.Invoke();
        StatusMessage.Value = T($"已新建笔记「{created.Title}」", $"Created note \"{created.Title}\"");
        return created;
    }

    /// <summary>
    /// Moves the active note to Trash, or permanently deletes it if it is already in Trash,
    /// then updates <see cref="VisibleNotes"/> and advances selection cleanly.
    /// </summary>
    public void DeleteActiveNote()
    {
        NoteDocument? note = SelectedNote;
        if (note is null)
            return;

        string deletedTitle = note.Title;
        bool permanent = note.IsDeleted;
        int previousIndex = FindVisibleNoteIndex(note.Id);

        bool deleted;
        _storeChangeSuppressionDepth++;
        try
        {
            deleted = Store.DeleteNote(note.Id, permanent: permanent);
        }
        finally
        {
            _storeChangeSuppressionDepth--;
        }

        if (!deleted)
            return;

        _visibleNotes = Store.QueryNotes(SelectedFolderId.Value, SearchQuery.Value);
        OnPropertyChanged(nameof(VisibleNotes));

        string? nextNoteId = null;
        if (_visibleNotes.Count > 0)
        {
            int targetIndex = previousIndex < 0
                ? 0
                : (previousIndex >= _visibleNotes.Count ? _visibleNotes.Count - 1 : previousIndex);
            nextNoteId = _visibleNotes[targetIndex].Id;
        }

        SelectNote(nextNoteId);
        NotesListChanged?.Invoke();
        StatusMessage.Value = permanent
            ? T($"已永久删除「{deletedTitle}」", $"Permanently deleted \"{deletedTitle}\"")
            : T($"已将「{deletedTitle}」移至废纸篓", $"Moved \"{deletedTitle}\" to Trash");
    }

    /// <summary>
    /// Restores the currently selected soft-deleted note from Trash back to its content folder.
    /// </summary>
    public void RestoreActiveNote()
    {
        NoteDocument? note = SelectedNote;
        if (note is null || !note.IsDeleted)
            return;

        string title = note.Title;
        bool restored;
        _storeChangeSuppressionDepth++;
        try
        {
            restored = Store.RestoreNote(note.Id);
        }
        finally
        {
            _storeChangeSuppressionDepth--;
        }

        if (!restored)
            return;

        RefreshVisibleNotes(ensureValidSelection: true);
        StatusMessage.Value = T($"已从废纸篓恢复「{title}」", $"Restored \"{title}\" from Trash");
    }

    /// <summary>
    /// Moves the currently selected note to <paramref name="folderId"/> and refreshes <see cref="VisibleNotes"/>.
    /// </summary>
    /// <param name="folderId">Destination folder identifier.</param>
    public void MoveActiveNoteToFolder(string folderId)
    {
        NoteDocument? note = SelectedNote;
        if (note is null || string.IsNullOrWhiteSpace(folderId))
            return;

        bool moved;
        _storeChangeSuppressionDepth++;
        try
        {
            moved = Store.MoveNoteToFolder(note.Id, folderId);
        }
        finally
        {
            _storeChangeSuppressionDepth--;
        }

        if (!moved)
            return;

        RefreshVisibleNotes(ensureValidSelection: true);
        StatusMessage.Value = T($"已移动笔记「{note.Title}」", $"Moved note \"{note.Title}\"");
    }

    /// <summary>
    /// Toggles the pinned status of the currently active note and refreshes <see cref="VisibleNotes"/>.
    /// </summary>
    public void TogglePinActiveNote()
    {
        NoteDocument? note = SelectedNote;
        if (note is null || note.IsDeleted)
            return;

        string activeId = note.Id;
        bool toggled;
        _storeChangeSuppressionDepth++;
        try
        {
            toggled = Store.TogglePin(activeId);
        }
        finally
        {
            _storeChangeSuppressionDepth--;
        }

        if (!toggled)
            return;

        string? previousSelectedId = SelectedNoteId.Value;
        RefreshVisibleNotes(ensureValidSelection: true);

        if (string.Equals(SelectedNoteId.Value, previousSelectedId, StringComparison.Ordinal))
        {
            NotifyNoteActionCommandsCanExecuteChanged();
            OnPropertyChanged(nameof(SelectedNote));
            ActiveNoteChanged?.Invoke();
        }

        StatusMessage.Value = note.IsPinned
            ? T($"已置顶「{note.Title}」", $"Pinned \"{note.Title}\"")
            : T($"已取消置顶「{note.Title}」", $"Unpinned \"{note.Title}\"");
    }

    /// <summary>
    /// Toggles between Light Mode and Dark Mode and rebuilds <see cref="CurrentTheme"/>.
    /// </summary>
    public void ToggleTheme()
    {
        IsDarkMode.Value = !IsDarkMode.Value;
        StatusMessage.Value = IsDarkMode.Value
            ? T("已切换为深色外观", "Switched to Dark Mode")
            : T("已切换为浅色外观", "Switched to Light Mode");
    }

    /// <summary>
    /// Toggles between Liquid Glass and Classic Sequoia visual styles and rebuilds <see cref="CurrentTheme"/>.
    /// </summary>
    public void ToggleVisualStyle()
    {
        UseLiquidGlass.Value = !UseLiquidGlass.Value;
        StatusMessage.Value = UseLiquidGlass.Value
            ? T("已切换为液态玻璃风格", "Switched to Liquid Glass style")
            : T("已切换为经典 Sequoia 风格", "Switched to Classic Sequoia style");
    }

    /// <summary>
    /// Toggles <see cref="MacLocalization.Current"/> between Simplified Chinese and English
    /// and raises <see cref="LanguageChanged"/>.
    /// </summary>
    public void ToggleLanguage()
    {
        _togglingLanguage = true;
        try
        {
            MacLocalization.Current.ToggleChineseEnglish();
        }
        finally
        {
            _togglingLanguage = false;
        }

        StatusMessage.Value = T("语言已切换为简体中文", "Language switched to English");
        OnPropertyChanged(nameof(IsChinese));
        LanguageChanged?.Invoke();
    }

    /// <summary>
    /// Applies a custom OKLCH brand accent <paramref name="color"/> and rebuilds <see cref="CurrentTheme"/>.
    /// </summary>
    /// <param name="color">The brand accent seed color.</param>
    public void SetBrandAccent(MacColor color)
    {
        if (BrandAccent.Value != color)
            BrandAccent.Value = color;

        string hex = color.ToHex(includeAlpha: false);
        StatusMessage.Value = T($"主题强调色已更新为 {hex}", $"Brand accent updated to {hex}");
    }

    /// <summary>
    /// Exports the currently active note as a self-contained Markdown document with YAML front matter.
    /// Returns an empty string if no note is selected.
    /// </summary>
    /// <returns>The exported Markdown text for the active note.</returns>
    public string ExportActiveNoteMarkdown()
    {
        NoteDocument? note = SelectedNote;
        if (note is null)
        {
            StatusMessage.Value = T("当前没有选中的笔记可导出", "No active note selected to export");
            return string.Empty;
        }

        string body = note.MarkdownBody ?? string.Empty;
        var sb = new StringBuilder(body.Length + 192);
        sb.Append("---\n");
        sb.Append("title: ").Append(SanitizeFrontMatterValue(note.Title)).Append('\n');
        sb.Append("folder: ").Append(SanitizeFrontMatterValue(note.FolderId)).Append('\n');
        sb.Append("pinned: ").Append(note.IsPinned ? "true" : "false").Append('\n');
        sb.Append("updatedUtc: ")
          .Append(NormalizeUtc(note.UpdatedUtc).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture))
          .Append('\n');

        if (note.Tags != null && note.Tags.Count > 0)
        {
            sb.Append("tags: [");
            for (int i = 0; i < note.Tags.Count; i++)
            {
                if (i > 0)
                    sb.Append(", ");
                sb.Append(SanitizeFrontMatterValue(note.Tags[i]));
            }
            sb.Append("]\n");
        }

        sb.Append("---\n\n");

        if (string.IsNullOrWhiteSpace(body))
        {
            sb.Append("# ").Append(note.Title).Append('\n');
        }
        else
        {
            sb.Append(body);
            if (!body.EndsWith("\n", StringComparison.Ordinal))
                sb.Append('\n');
        }

        StatusMessage.Value = T($"已导出 Markdown：{note.Title}", $"Exported Markdown: {note.Title}");
        return sb.ToString();
    }

    /// <summary>
    /// Persists pending store changes via <see cref="NoteStore.FlushAutoSave"/> and updates <see cref="StatusMessage"/>.
    /// </summary>
    /// <returns><see langword="true"/> if unsaved changes were persisted to disk; otherwise, <see langword="false"/>.</returns>
    public bool FlushAutoSave()
    {
        bool hadUnsavedChanges = Store.HasUnsavedChanges;
        bool hasAutoSavePath = !string.IsNullOrWhiteSpace(Store.AutoSavePath);

        bool saved = Store.FlushAutoSave();
        if (saved)
        {
            StatusMessage.Value = T("笔记已保存到本地文件", "Notes saved to disk");
        }
        else if (!hasAutoSavePath)
        {
            StatusMessage.Value = T("内存快照已是最新（未配置自动保存路径）", "In-memory notes ready (no auto-save path configured)");
        }
        else if (!hadUnsavedChanges)
        {
            StatusMessage.Value = T("所有更改已是最新状态", "All changes are already saved");
        }
        else
        {
            StatusMessage.Value = T("保存失败，请检查自动保存路径与权限", "Save failed; please verify auto-save path and permissions");
        }

        return saved;
    }

    /// <summary>
    /// Selects localized bilingual text using <see cref="MacLocalization.Current"/>:
    /// returns <paramref name="zh"/> when Chinese is active, otherwise <paramref name="en"/>.
    /// </summary>
    /// <param name="zh">Simplified Chinese text.</param>
    /// <param name="en">English text.</param>
    /// <returns>The localized string for the active language.</returns>
    public string T(string zh, string en) => MacLocalization.Current.Pick(zh, en);

    /// <summary>
    /// Releases all reactive subscriptions held by this ViewModel.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        Store.Changed -= OnStoreChanged;
        UndoHistory.HistoryChanged -= OnUndoHistoryChanged;
        MacLocalization.Current.LanguageChanged -= OnGlobalLanguageChanged;

        for (int i = 0; i < _subscriptions.Count; i++)
            _subscriptions[i].Dispose();

        _subscriptions.Clear();
    }

    private void WireReactiveSubscriptions()
    {
        _subscriptions.Add(SelectedFolderId.Subscribe(folderId =>
        {
            if (_syncingFolder)
                return;

            string normalized = string.IsNullOrWhiteSpace(folderId) ? NoteStore.AllFolderId : folderId.Trim();
            if (!string.Equals(normalized, folderId, StringComparison.Ordinal))
            {
                SetSelectedFolderSilently(normalized);
            }
            else
            {
                OnPropertyChanged(nameof(SelectedFolderId));
            }

            RefreshVisibleNotes(ensureValidSelection: true);
        }, emitInitial: false));

        _subscriptions.Add(SearchQuery.Subscribe(query =>
        {
            if (_syncingSearch)
                return;

            if (query is null)
            {
                SetSearchQuerySilently(string.Empty);
            }
            else
            {
                OnPropertyChanged(nameof(SearchQuery));
            }

            RefreshVisibleNotes(ensureValidSelection: true);
        }, emitInitial: false));

        _subscriptions.Add(SelectedNoteId.Subscribe(_ =>
        {
            SyncEditorFromSelectedNote();
            NotifyNoteActionCommandsCanExecuteChanged();
            OnPropertyChanged(nameof(SelectedNoteId));
            OnPropertyChanged(nameof(SelectedNote));
            ActiveNoteChanged?.Invoke();
        }, emitInitial: false));

        _subscriptions.Add(EditorTitle.Subscribe(title =>
        {
            if (_syncingEditor)
                return;

            UpdateActiveNoteTitle(title ?? string.Empty);
        }, emitInitial: false));

        _subscriptions.Add(EditorBody.Subscribe(body =>
        {
            if (_syncingEditor)
                return;

            UpdateActiveNoteBody(body ?? string.Empty);
        }, emitInitial: false));

        _subscriptions.Add(ShowSplitPreview.Subscribe(show =>
        {
            OnPropertyChanged(nameof(ShowSplitPreview));
            StatusMessage.Value = show
                ? T("已开启分栏实时预览", "Split Markdown preview enabled")
                : T("已切换为专注编辑模式", "Focused editor mode enabled");
        }, emitInitial: false));

        _subscriptions.Add(IsDarkMode.Subscribe(_ =>
        {
            OnPropertyChanged(nameof(IsDarkMode));
            RebuildThemeAndNotify();
        }, emitInitial: false));

        _subscriptions.Add(UseLiquidGlass.Subscribe(_ =>
        {
            OnPropertyChanged(nameof(UseLiquidGlass));
            RebuildThemeAndNotify();
        }, emitInitial: false));

        _subscriptions.Add(BrandAccent.Subscribe(_ =>
        {
            OnPropertyChanged(nameof(BrandAccent));
            RebuildThemeAndNotify();
        }, emitInitial: false));

        _subscriptions.Add(StatusMessage.Subscribe(_ =>
        {
            OnPropertyChanged(nameof(StatusMessage));
        }, emitInitial: false));

        Store.Changed += OnStoreChanged;
        UndoHistory.HistoryChanged += OnUndoHistoryChanged;
        MacLocalization.Current.LanguageChanged += OnGlobalLanguageChanged;
    }

    private void ApplyNoteTitle(string noteId, string title, DateTime updatedUtc)
    {
        NoteDocument? note = Store.FindById(noteId);
        if (note is null)
            return;

        note.Title = title;
        note.UpdatedUtc = updatedUtc;

        MarkStoreDirtySilently();

        bool isActive = string.Equals(SelectedNoteId.Value, noteId, StringComparison.Ordinal);
        if (isActive)
            SetEditorTitleSilently(title);

        RefreshVisibleNotes(ensureValidSelection: false);
        OnPropertyChanged(nameof(EditorTitle));
        if (isActive)
        {
            OnPropertyChanged(nameof(SelectedNote));
            if (UndoHistory.IsExecutingHistory)
                ActiveNoteChanged?.Invoke();
        }
    }

    private void ApplyNoteBody(string noteId, string body, DateTime updatedUtc)
    {
        NoteDocument? note = Store.FindById(noteId);
        if (note is null)
            return;

        note.MarkdownBody = body;
        note.UpdatedUtc = updatedUtc;

        MarkStoreDirtySilently();

        bool isActive = string.Equals(SelectedNoteId.Value, noteId, StringComparison.Ordinal);
        if (isActive)
            SetEditorBodySilently(body);

        RefreshVisibleNotes(ensureValidSelection: false);
        OnPropertyChanged(nameof(EditorBody));
        if (isActive)
        {
            OnPropertyChanged(nameof(SelectedNote));
            if (UndoHistory.IsExecutingHistory)
                ActiveNoteChanged?.Invoke();
        }
    }

    private void ApplyNoteTags(string noteId, List<string> tags, DateTime updatedUtc)
    {
        NoteDocument? note = Store.FindById(noteId);
        if (note is null)
            return;

        note.Tags = new List<string>(tags);
        note.UpdatedUtc = updatedUtc;

        MarkStoreDirtySilently();

        RefreshVisibleNotes(ensureValidSelection: false);
        if (string.Equals(SelectedNoteId.Value, noteId, StringComparison.Ordinal))
        {
            OnPropertyChanged(nameof(SelectedNote));
            ActiveNoteChanged?.Invoke();
        }
    }

    private void MarkStoreDirtySilently()
    {
        _storeChangeSuppressionDepth++;
        try
        {
            Store.MarkDirty();
        }
        finally
        {
            _storeChangeSuppressionDepth--;
        }
    }

    private void RefreshVisibleNotes(bool ensureValidSelection)
    {
        _visibleNotes = Store.QueryNotes(SelectedFolderId.Value, SearchQuery.Value);
        OnPropertyChanged(nameof(VisibleNotes));

        if (ensureValidSelection)
        {
            string? currentId = SelectedNoteId.Value;
            bool stillVisible = !string.IsNullOrEmpty(currentId) && FindVisibleNoteIndex(currentId!) >= 0;
            if (!stillVisible)
            {
                string? fallbackId = _visibleNotes.Count > 0 ? _visibleNotes[0].Id : null;
                if (!string.Equals(SelectedNoteId.Value, fallbackId, StringComparison.Ordinal))
                {
                    SelectedNoteId.Value = fallbackId;
                }
                else
                {
                    SyncEditorFromSelectedNote();
                    NotifyNoteActionCommandsCanExecuteChanged();
                }
            }
        }

        NotesListChanged?.Invoke();
    }

    private void SyncEditorFromSelectedNote()
    {
        NoteDocument? note = SelectedNote;
        _syncingEditor = true;
        try
        {
            EditorTitle.Value = note?.Title ?? string.Empty;
            EditorBody.Value = note?.MarkdownBody ?? string.Empty;
        }
        finally
        {
            _syncingEditor = false;
        }
    }

    private void SetEditorTitleSilently(string title)
    {
        _syncingEditor = true;
        try
        {
            EditorTitle.Value = title;
        }
        finally
        {
            _syncingEditor = false;
        }
    }

    private void SetEditorBodySilently(string body)
    {
        _syncingEditor = true;
        try
        {
            EditorBody.Value = body;
        }
        finally
        {
            _syncingEditor = false;
        }
    }

    private void SetSelectedFolderSilently(string folderId)
    {
        _syncingFolder = true;
        try
        {
            SelectedFolderId.Value = folderId;
        }
        finally
        {
            _syncingFolder = false;
        }

        OnPropertyChanged(nameof(SelectedFolderId));
    }

    private void SetSearchQuerySilently(string query)
    {
        _syncingSearch = true;
        try
        {
            SearchQuery.Value = query;
        }
        finally
        {
            _syncingSearch = false;
        }

        OnPropertyChanged(nameof(SearchQuery));
    }

    private void NotifyNoteActionCommandsCanExecuteChanged()
    {
        DeleteNoteCommand.NotifyCanExecuteChanged();
        TogglePinCommand.NotifyCanExecuteChanged();
    }

    private MacTheme BuildTheme() =>
        MacTheme.CreateCustom(
            mode: IsDarkMode.Value ? MacThemeMode.Dark : MacThemeMode.Light,
            style: UseLiquidGlass.Value ? MacVisualStyle.LiquidGlass : MacVisualStyle.Classic,
            customBrandAccent: BrandAccent.Value);

    private void RebuildThemeAndNotify()
    {
        _currentTheme = BuildTheme();
        OnPropertyChanged(nameof(CurrentTheme));
        ThemeChanged?.Invoke();
    }

    private int FindVisibleNoteIndex(string noteId)
    {
        for (int i = 0; i < _visibleNotes.Count; i++)
        {
            if (string.Equals(_visibleNotes[i].Id, noteId, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private void OnStoreChanged()
    {
        if (_disposed || _storeChangeSuppressionDepth > 0)
            return;

        string? previousSelectedId = SelectedNoteId.Value;
        RefreshVisibleNotes(ensureValidSelection: true);

        if (string.Equals(SelectedNoteId.Value, previousSelectedId, StringComparison.Ordinal))
        {
            SyncEditorFromSelectedNote();
            NotifyNoteActionCommandsCanExecuteChanged();
            OnPropertyChanged(nameof(SelectedNote));
            ActiveNoteChanged?.Invoke();
        }
    }

    private void OnUndoHistoryChanged()
    {
        if (_disposed)
            return;

        OnPropertyChanged(nameof(UndoHistory));
    }

    private void OnGlobalLanguageChanged(string _)
    {
        if (_disposed || _togglingLanguage)
            return;

        OnPropertyChanged(nameof(IsChinese));
        LanguageChanged?.Invoke();
    }

    private static List<string> NormalizeTags(IReadOnlyList<string>? tags)
    {
        var result = new List<string>();
        if (tags is null || tags.Count == 0)
            return result;

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < tags.Count; i++)
        {
            string? raw = tags[i];
            if (string.IsNullOrWhiteSpace(raw))
                continue;

            string trimmed = raw!.Trim();
            if (trimmed.Length > 0 && seen.Add(trimmed))
                result.Add(trimmed);
        }

        return result;
    }

    private static bool TagsSequenceEqual(List<string>? current, List<string> next)
    {
        int currentCount = current?.Count ?? 0;
        if (currentCount != next.Count)
            return false;

        for (int i = 0; i < currentCount; i++)
        {
            if (!string.Equals(current![i], next[i], StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private static DateTime NormalizeUtc(DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
    }

    private static string SanitizeFrontMatterValue(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        string text = value!;
        var sb = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\r' || c == '\n')
            {
                sb.Append(' ');
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString().Trim();
    }

    private sealed class TitleEditState
    {
        public TitleEditState(
            string noteId,
            string beforeTitle,
            DateTime beforeUpdatedUtc,
            string afterTitle,
            DateTime afterUpdatedUtc,
            DateTime editedUtc)
        {
            NoteId = noteId;
            BeforeTitle = beforeTitle;
            BeforeUpdatedUtc = beforeUpdatedUtc;
            AfterTitle = afterTitle;
            AfterUpdatedUtc = afterUpdatedUtc;
            LastEditedUtc = editedUtc;
        }

        public string NoteId { get; }

        public string BeforeTitle { get; }

        public DateTime BeforeUpdatedUtc { get; }

        public string AfterTitle { get; set; }

        public DateTime AfterUpdatedUtc { get; set; }

        public DateTime LastEditedUtc { get; set; }
    }
}
