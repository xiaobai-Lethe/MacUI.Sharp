using System.Globalization;
using System.Reflection;
using MacNotes;
using MacNotes.Models;
using MacNotes.Services;
using MacNotes.ViewModels;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Diagnostics;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Headless;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.V09;

/// <summary>
/// Comprehensive 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) xUnit v3 verification suite for
/// <c>V0.9-RC3</c> (<c>0.9.0-rc.3</c>) covering the <c>samples/MacNotes</c> reference desktop app
/// (<see cref="NoteStore"/>, <see cref="MacNotesViewModel"/>, <see cref="MacNotesWindowFactory"/>,
/// headless E2E flows, offscreen Skia snapshot stability, and accessibility tree hygiene),
/// modularized <c>ProStudioPage</c> partial files, and full bilingual VitePress documentation integrity.
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V09RC3MacNotesAndModularDemoTests : IDisposable
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    private static readonly string[] ExpectedEnglishDocRelativePaths =
    {
        "docs/en/index.md",
        "docs/en/usage/getting-started.md",
        "docs/en/usage/controls-guide.md",
        "docs/en/usage/theming-and-liquid-glass.md",
        "docs/en/usage/headless-and-devtools.md",
        "docs/en/development/nativeaot-and-packaging.md",
        "docs/en/development/platforms-and-accessibility.md",
        "docs/en/help/faq-and-troubleshooting.md"
    };

    private static readonly string[] ExpectedProStudioPartialFiles =
    {
        "samples/MacUI.Sharp.Demo/Pages/ProStudioPage.cs",
        "samples/MacUI.Sharp.Demo/Pages/ProStudioPage.IconsAndDragDrop.cs",
        "samples/MacUI.Sharp.Demo/Pages/ProStudioPage.FormsAndWindowStudio.cs",
        "samples/MacUI.Sharp.Demo/Pages/ProStudioPage.EditorsAndWorkspace.cs"
    };

    private static readonly string[] ExpectedProStudioSectionBuilders =
    {
        "BuildV05IconGalleryCard",
        "BuildV05DragDropAndRichClipboardCard",
        "BuildV05FormAndAsyncCommandCard",
        "BuildV05ScreenAndWindowControlsCard",
        "BuildTransitionAnimationStudioCard",
        "BuildWindowMinimizeAndMaximizeCard",
        "BuildV02PlatformAndEngineCard",
        "BuildExperimentalGenieCard",
        "BuildCodeEditorAndKeyRecorderCard",
        "BuildPropertyGridAndSvgStudioCard",
        "BuildCascaderAndColumnViewCard",
        "BuildSplitWorkspaceAndStatusBarCard"
    };

    public V09RC3MacNotesAndModularDemoTests()
    {
        ResetGlobalState();
    }

    public void Dispose()
    {
        ResetGlobalState();
    }

    private static void ResetGlobalState()
    {
        MacWindowManager.CloseAll();
        MacWindowManager.UnbindHost();
        MacWindowManager.ShutdownMode = MacShutdownMode.OnLastWindowClose;
        MacWindowManager.MainWindow = null;
        MacScreen.RegisterProvider(null);
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
    }

    private static void AssertValidPngHeader(byte[]? pngBytes)
    {
        Assert.NotNull(pngBytes);
        Assert.True(pngBytes!.Length > PngSignature.Length);
        for (int i = 0; i < PngSignature.Length; i++)
        {
            Assert.Equal(PngSignature[i], pngBytes[i]);
        }
    }

    private static void AssertCanvasCoordinatesFinite(RecordingCanvas canvas)
    {
        for (int i = 0; i < canvas.Records.Count; i++)
        {
            MacRect b = canvas.Records[i].Bounds;
            Assert.False(float.IsNaN(b.X) || float.IsInfinity(b.X), "Non-finite X in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Y) || float.IsInfinity(b.Y), "Non-finite Y in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Width) || float.IsInfinity(b.Width), "Non-finite Width in " + canvas.Records[i].Command);
            Assert.False(float.IsNaN(b.Height) || float.IsInfinity(b.Height), "Non-finite Height in " + canvas.Records[i].Command);
        }
    }

    private static MacStatusBarItem? FindStatusBarItem(MacStatusBar statusBar, string id)
    {
        IReadOnlyList<MacStatusBarItem> items = statusBar.Items;
        for (int i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Id, id, StringComparison.Ordinal))
                return items[i];
        }

        return null;
    }

    private static MacSidebarItem? FindSidebarItem(MacSidebar sidebar, string id)
    {
        IReadOnlyList<MacSidebarItem> items = sidebar.Items;
        for (int i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Id, id, StringComparison.Ordinal))
                return items[i];
        }

        return null;
    }

    private static void CollectAccessibilityNodes(MacAccessibilityNode node, List<MacAccessibilityNode> target)
    {
        target.Add(node);
        for (int i = 0; i < node.Children.Count; i++)
        {
            CollectAccessibilityNodes(node.Children[i], target);
        }
    }

    private static string ResolveRepositoryRoot()
    {
        string? current = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(current))
        {
            string candidate = Path.Combine(current!, "MacUI.Sharp.sln");
            if (File.Exists(candidate))
                return current!;

            DirectoryInfo? parent = Directory.GetParent(current!);
            current = parent?.FullName;
        }

        throw new DirectoryNotFoundException(
            "Could not locate MacUI.Sharp.sln walking upward from AppContext.BaseDirectory: " + AppContext.BaseDirectory);
    }

    private static string ResolveRepoPath(string repoRoot, string relativeForwardSlashPath)
    {
        string[] segments = relativeForwardSlashPath.Split('/');
        string fullPath = repoRoot;
        for (int i = 0; i < segments.Length; i++)
        {
            fullPath = Path.Combine(fullPath, segments[i]);
        }

        return fullPath;
    }

    // =========================================================================
    // 1. NoteStore Persistence, CRUD, Query & Search (4 tests)
    // =========================================================================

    [Fact]
    public void NoteStore_CreateSampleStore_Crud_Pin_Move_SoftDelete_Restore_AndPermanentDelete()
    {
        NoteStore store = NoteStore.CreateSampleStore();

        Assert.Equal(5, store.Folders.Count);
        Assert.Equal(4, store.Notes.Count);
        Assert.False(store.HasUnsavedChanges);
        Assert.Equal(4, store.CountNotesInFolder(NoteStore.AllFolderId));
        Assert.Equal(2, store.CountNotesInFolder(NoteStore.PinnedFolderId));
        Assert.Equal(2, store.CountNotesInFolder(NoteStore.EngineeringFolderId));
        Assert.Equal(2, store.CountNotesInFolder(NoteStore.IdeasFolderId));
        Assert.Equal(0, store.CountNotesInFolder(NoteStore.TrashFolderId));

        int changedCount = 0;
        store.Changed += () => changedCount++;

        NoteDocument created = store.CreateNote(
            folderId: NoteStore.IdeasFolderId,
            title: "Sprint Checklist",
            markdownBody: "# Sprint Checklist\n\nShip V0.9-RC3 with zero warnings.");

        Assert.False(string.IsNullOrWhiteSpace(created.Id));
        Assert.Equal(NoteStore.IdeasFolderId, created.FolderId);
        Assert.Equal("Sprint Checklist", created.Title);
        Assert.False(created.IsPinned);
        Assert.False(created.IsDeleted);
        Assert.True(created.WordCount >= 7);
        Assert.Equal("Ship V0.9-RC3 with zero warnings.", created.Excerpt);
        Assert.True(store.HasUnsavedChanges);
        Assert.Equal(1, changedCount);
        Assert.Same(created, store.FindById(created.Id));
        Assert.Equal(5, store.CountNotesInFolder(NoteStore.AllFolderId));
        Assert.Equal(3, store.CountNotesInFolder(NoteStore.IdeasFolderId));

        // Pin & unpin active note
        Assert.True(store.TogglePin(created.Id));
        Assert.True(created.IsPinned);
        Assert.Equal(3, store.CountNotesInFolder(NoteStore.PinnedFolderId));

        Assert.True(store.TogglePin(created.Id));
        Assert.False(created.IsPinned);
        Assert.Equal(2, store.CountNotesInFolder(NoteStore.PinnedFolderId));

        // Move between content folders; reject virtual collections
        Assert.False(store.MoveNoteToFolder(created.Id, NoteStore.AllFolderId));
        Assert.False(store.MoveNoteToFolder(created.Id, NoteStore.PinnedFolderId));
        Assert.True(store.MoveNoteToFolder(created.Id, NoteStore.EngineeringFolderId));
        Assert.Equal(NoteStore.EngineeringFolderId, created.FolderId);
        Assert.Equal(3, store.CountNotesInFolder(NoteStore.EngineeringFolderId));
        Assert.Equal(2, store.CountNotesInFolder(NoteStore.IdeasFolderId));

        // Soft delete -> Trash -> Restore -> Permanent delete
        Assert.True(store.DeleteNote(created.Id, permanent: false));
        Assert.True(created.IsDeleted);
        Assert.False(store.DeleteNote(created.Id, permanent: false));
        Assert.False(store.TogglePin(created.Id));
        Assert.Equal(1, store.CountNotesInFolder(NoteStore.TrashFolderId));
        Assert.Equal(4, store.CountNotesInFolder(NoteStore.AllFolderId));

        Assert.True(store.RestoreNote(created.Id));
        Assert.False(created.IsDeleted);
        Assert.False(store.RestoreNote(created.Id));
        Assert.Equal(0, store.CountNotesInFolder(NoteStore.TrashFolderId));
        Assert.Equal(5, store.CountNotesInFolder(NoteStore.AllFolderId));

        Assert.True(store.DeleteNote(created.Id, permanent: true));
        Assert.Null(store.FindById(created.Id));
        Assert.Equal(4, store.Notes.Count);
        Assert.True(changedCount >= 6);
    }

    [Fact]
    public void NoteStore_QueryNotes_SortsPinnedFirst_FiltersByFolder_AndSearchesTitleBodyAndTagsCaseInsensitively()
    {
        var store = new NoteStore();

        NoteDocument olderPinned = store.CreateNote(NoteStore.EngineeringFolderId, "Pinned Architecture", "Core layout specification");
        olderPinned.Tags.Add("oklch");
        olderPinned.IsPinned = true;
        olderPinned.UpdatedUtc = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);

        NoteDocument newerPinned = store.CreateNote(NoteStore.IdeasFolderId, "Pinned Design Vision", "Native Wayland EGL composition");
        newerPinned.Tags.Add("liquid-glass");
        newerPinned.IsPinned = true;
        newerPinned.UpdatedUtc = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);

        NoteDocument newerRegular = store.CreateNote(NoteStore.EngineeringFolderId, "Benchmark Results", "Zero wakeup idle loop telemetry");
        newerRegular.Tags.Add("benchmark");
        newerRegular.UpdatedUtc = new DateTime(2026, 12, 15, 8, 0, 0, DateTimeKind.Utc);

        NoteDocument olderRegular = store.CreateNote(NoteStore.IdeasFolderId, "Shortcut Map", "Keyboard workflow notes");
        olderRegular.Tags.Add("productivity");
        olderRegular.UpdatedUtc = new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc);

        NoteDocument trashed = store.CreateNote(NoteStore.EngineeringFolderId, "Obsolete Draft", "Legacy scratchpad");
        trashed.UpdatedUtc = new DateTime(2026, 12, 15, 9, 0, 0, DateTimeKind.Utc);
        Assert.True(store.DeleteNote(trashed.Id, permanent: false));

        // All folder: pinned notes first (newest first), then unpinned (newest first), excluding Trash
        IReadOnlyList<NoteDocument> allNotes = store.QueryNotes(NoteStore.AllFolderId);
        Assert.Equal(4, allNotes.Count);
        Assert.Same(newerPinned, allNotes[0]);
        Assert.Same(olderPinned, allNotes[1]);
        Assert.Same(newerRegular, allNotes[2]);
        Assert.Same(olderRegular, allNotes[3]);

        // Pinned smart collection
        IReadOnlyList<NoteDocument> pinnedNotes = store.QueryNotes(NoteStore.PinnedFolderId);
        Assert.Equal(2, pinnedNotes.Count);
        Assert.Same(newerPinned, pinnedNotes[0]);
        Assert.Same(olderPinned, pinnedNotes[1]);

        // Engineering content folder
        IReadOnlyList<NoteDocument> engineeringNotes = store.QueryNotes(NoteStore.EngineeringFolderId);
        Assert.Equal(2, engineeringNotes.Count);
        Assert.Same(olderPinned, engineeringNotes[0]);
        Assert.Same(newerRegular, engineeringNotes[1]);

        // Trash folder
        NoteDocument trashedResult = Assert.Single(store.QueryNotes(NoteStore.TrashFolderId));
        Assert.Same(trashed, trashedResult);

        // Case-insensitive search across title, Markdown body, and tags
        NoteDocument byTitle = Assert.Single(store.QueryNotes(NoteStore.AllFolderId, "BENCHMARK RESULTS"));
        Assert.Same(newerRegular, byTitle);

        NoteDocument byBody = Assert.Single(store.QueryNotes(NoteStore.AllFolderId, "wAyLaNd egl"));
        Assert.Same(newerPinned, byBody);

        NoteDocument byTag = Assert.Single(store.QueryNotes(NoteStore.AllFolderId, "OKLCH"));
        Assert.Same(olderPinned, byTag);

        Assert.Empty(store.QueryNotes(NoteStore.AllFolderId, "nonexistent-search-token-xyz"));
    }

    [Fact]
    public void NoteStore_SaveToJson_And_LoadFromJson_LosslessRoundTrip_AndMalformedRejection()
    {
        var original = new NoteStore();

        NoteDocument richNote = original.CreateNote(
            folderId: NoteStore.EngineeringFolderId,
            title: "液态玻璃 \"Quote\" & Escapes \\ Test",
            markdownBody:
                "# 渲染API 验证笔记\n\n" +
                "Line 1 with \"double quotes\", backslash C:\\src\\MacNotes, and\ttabs.\r\n" +
                "```csharp\n" +
                "Console.WriteLine(\"你好 MacUI.Sharp\");\n" +
                "```\n" +
                "- [x] 零反射 JSON 持久化");
        richNote.Tags.Add("cjk-中文");
        richNote.Tags.Add("json\"escape");
        richNote.IsPinned = true;
        richNote.CreatedUtc = new DateTime(2026, 12, 10, 8, 15, 30, DateTimeKind.Utc);
        richNote.UpdatedUtc = new DateTime(2026, 12, 15, 1, 30, 45, DateTimeKind.Utc);

        NoteDocument deletedNote = original.CreateNote(NoteStore.IdeasFolderId, "Trashed Idea", "Will stay in trash");
        Assert.True(original.DeleteNote(deletedNote.Id, permanent: false));

        string json = original.SaveToJson();
        Assert.False(string.IsNullOrWhiteSpace(json));
        Assert.Contains("\"notes\"", json, StringComparison.Ordinal);

        var reloaded = new NoteStore();
        Assert.True(reloaded.LoadFromJson(json));
        Assert.False(reloaded.HasUnsavedChanges);
        Assert.Equal(original.Folders.Count, reloaded.Folders.Count);
        Assert.Equal(2, reloaded.Notes.Count);

        NoteDocument? restoredRich = reloaded.FindById(richNote.Id);
        Assert.NotNull(restoredRich);
        Assert.Equal(richNote.FolderId, restoredRich!.FolderId);
        Assert.Equal(richNote.Title, restoredRich.Title);
        Assert.Equal(richNote.MarkdownBody, restoredRich.MarkdownBody);
        Assert.Equal(richNote.Tags, restoredRich.Tags);
        Assert.True(restoredRich.IsPinned);
        Assert.False(restoredRich.IsDeleted);
        Assert.Equal(richNote.CreatedUtc, restoredRich.CreatedUtc);
        Assert.Equal(richNote.UpdatedUtc, restoredRich.UpdatedUtc);

        NoteDocument? restoredDeleted = reloaded.FindById(deletedNote.Id);
        Assert.NotNull(restoredDeleted);
        Assert.True(restoredDeleted!.IsDeleted);

        // Malformed JSON payloads fail gracefully without throwing or mutating existing store state
        string[] malformedPayloads =
        {
            string.Empty,
            "   \r\n\t  ",
            "{ malformed json",
            "[]",
            "{}",
            "{\"version\": 1, \"notes\": \"not-an-array\"}",
            "{\"version\": 0, \"notes\": []}"
        };

        for (int i = 0; i < malformedPayloads.Length; i++)
        {
            Assert.False(reloaded.LoadFromJson(malformedPayloads[i]));
        }

        Assert.Equal(2, reloaded.Notes.Count);
        Assert.NotNull(reloaded.FindById(richNote.Id));
    }

    [Fact]
    public void NoteStore_SaveToFile_LoadFromFile_And_FlushAutoSave_RoundTripWithTempFileCleanup()
    {
        string tempDir = Path.Combine(
            Path.GetTempPath(),
            "MacUISharp_V09RC3_NoteStore_" + Guid.NewGuid().ToString("N"));
        string filePath = Path.Combine(tempDir, "nested", "macnotes-store.json");
        string missingPath = Path.Combine(tempDir, "does-not-exist.json");

        try
        {
            NoteStore store = NoteStore.CreateSampleStore();
            string? savedCallbackPath = null;
            store.Saved += p => savedCallbackPath = p;

            Assert.True(store.SaveToFile(filePath));
            Assert.True(File.Exists(filePath));
            Assert.False(store.HasUnsavedChanges);
            Assert.True(store.LastSavedUtc.HasValue);
            Assert.Equal(filePath, savedCallbackPath);

            var loaded = new NoteStore();
            Assert.False(loaded.LoadFromFile(missingPath));
            Assert.True(loaded.LoadFromFile(filePath));
            Assert.Equal(store.Notes.Count, loaded.Notes.Count);
            Assert.Equal(store.Notes[0].Title, loaded.FindById(store.Notes[0].Id)?.Title);

            // Auto-save flushes only when dirty and AutoSavePath is set
            store.AutoSavePath = filePath;
            Assert.False(store.FlushAutoSave());

            NoteDocument added = store.CreateNote(
                NoteStore.EngineeringFolderId,
                "Auto-Saved Snapshot",
                "Verified atomic FlushAutoSave write.");
            Assert.True(store.HasUnsavedChanges);
            Assert.True(store.FlushAutoSave());
            Assert.False(store.HasUnsavedChanges);

            var reloadedAfterAutoSave = new NoteStore();
            Assert.True(reloadedAfterAutoSave.LoadFromFile(filePath));
            NoteDocument? persistedNote = reloadedAfterAutoSave.FindById(added.Id);
            Assert.NotNull(persistedNote);
            Assert.Equal("Auto-Saved Snapshot", persistedNote!.Title);
            Assert.Equal("Verified atomic FlushAutoSave write.", persistedNote.MarkdownBody);
        }
        finally
        {
            if (Directory.Exists(tempDir))
                Directory.Delete(tempDir, recursive: true);
        }
    }

    // =========================================================================
    // 2. MacNotesViewModel MVVM, Undo/Redo, Theme & Localization (4 tests)
    // =========================================================================

    [Fact]
    public void MacNotesViewModel_Commands_NewDeletePinPreview_AndMarkdownExport_UpdateObservableState()
    {
        using var vm = new MacNotesViewModel();

        Assert.Equal(4, vm.VisibleNotes.Count);
        Assert.NotNull(vm.SelectedNote);
        Assert.True(vm.ShowSplitPreview.Value);

        int listChangedCount = 0;
        int activeChangedCount = 0;
        vm.NotesListChanged += () => listChangedCount++;
        vm.ActiveNoteChanged += () => activeChangedCount++;

        // NewNoteCommand creates and selects a fresh note
        Assert.True(vm.NewNoteCommand.CanExecute(null));
        vm.NewNoteCommand.Execute(null);

        Assert.Equal(5, vm.VisibleNotes.Count);
        Assert.NotNull(vm.SelectedNote);
        string createdId = vm.SelectedNote!.Id;
        Assert.Equal("Untitled Note", vm.EditorTitle.Value);
        Assert.True(listChangedCount > 0);
        Assert.True(activeChangedCount > 0);

        // TogglePinCommand pins and unpins cleanly
        Assert.True(vm.TogglePinCommand.CanExecute(null));
        Assert.False(vm.SelectedNote.IsPinned);
        vm.TogglePinCommand.Execute(null);
        Assert.True(vm.SelectedNote.IsPinned);
        vm.TogglePinCommand.Execute(null);
        Assert.False(vm.SelectedNote.IsPinned);

        // TogglePreviewCommand flips ShowSplitPreview
        vm.TogglePreviewCommand.Execute(null);
        Assert.False(vm.ShowSplitPreview.Value);
        vm.TogglePreviewCommand.Execute(null);
        Assert.True(vm.ShowSplitPreview.Value);

        // Tag normalization + YAML front matter Markdown export
        vm.SetActiveNoteTags(new[] { "  mvvm ", "rc3", "MVVM", "   " });
        Assert.Equal(new[] { "mvvm", "rc3" }, vm.SelectedNote.Tags);

        string exported = vm.ExportActiveNoteMarkdown();
        Assert.Contains("---", exported, StringComparison.Ordinal);
        Assert.Contains("title: Untitled Note", exported, StringComparison.Ordinal);
        Assert.Contains("tags: [mvvm, rc3]", exported, StringComparison.Ordinal);

        // DeleteNoteCommand soft-deletes to Trash, then permanently removes when in Trash
        Assert.True(vm.DeleteNoteCommand.CanExecute(null));
        vm.DeleteNoteCommand.Execute(null);
        Assert.Equal(4, vm.VisibleNotes.Count);
        Assert.Equal(1, vm.Store.CountNotesInFolder(NoteStore.TrashFolderId));

        vm.SelectFolder(NoteStore.TrashFolderId);
        NoteDocument trashedItem = Assert.Single(vm.VisibleNotes);
        Assert.Equal(createdId, trashedItem.Id);
        Assert.Equal(createdId, vm.SelectedNoteId.Value);

        vm.DeleteNoteCommand.Execute(null);
        Assert.Empty(vm.VisibleNotes);
        Assert.Equal(0, vm.Store.CountNotesInFolder(NoteStore.TrashFolderId));
        Assert.Null(vm.Store.FindById(createdId));
    }

    [Fact]
    public void MacNotesViewModel_UndoHistory_RestoresTitleAndBody_AndCoalescesRapidTitleEdits()
    {
        using var vm = new MacNotesViewModel();
        NoteDocument? active = vm.SelectedNote;
        Assert.NotNull(active);

        string originalTitle = active!.Title;
        string originalBody = active.MarkdownBody;

        Assert.False(vm.UndoHistory.CanUndo);
        Assert.False(vm.UndoCommand.CanExecute(null));
        Assert.False(vm.RedoCommand.CanExecute(null));

        // Consecutive rapid title edits within the coalesce window merge into a single undo entry
        vm.UpdateActiveNoteTitle("Draft Title v1");
        vm.UpdateActiveNoteTitle("Draft Title v2");

        Assert.Equal("Draft Title v2", active.Title);
        Assert.Equal("Draft Title v2", vm.EditorTitle.Value);
        Assert.Equal(1, vm.UndoHistory.UndoCount);
        Assert.True(vm.UndoCommand.CanExecute(null));

        // Editing Markdown body pushes a separate undo entry
        const string revisedBody = "# Revised Specification\n\nVerified undo/redo integration.";
        vm.UpdateActiveNoteBody(revisedBody);

        Assert.Equal(revisedBody, active.MarkdownBody);
        Assert.Equal(revisedBody, vm.EditorBody.Value);
        Assert.Equal(2, vm.UndoHistory.UndoCount);

        // Undo #1 restores original body while retaining the edited title
        vm.UndoCommand.Execute(null);
        Assert.Equal(originalBody, active.MarkdownBody);
        Assert.Equal(originalBody, vm.EditorBody.Value);
        Assert.Equal("Draft Title v2", active.Title);
        Assert.Equal(1, vm.UndoHistory.UndoCount);
        Assert.Equal(1, vm.UndoHistory.RedoCount);
        Assert.True(vm.RedoCommand.CanExecute(null));

        // Undo #2 restores original title in one coalesced step
        vm.UndoCommand.Execute(null);
        Assert.Equal(originalTitle, active.Title);
        Assert.Equal(originalTitle, vm.EditorTitle.Value);
        Assert.False(vm.UndoCommand.CanExecute(null));
        Assert.Equal(2, vm.UndoHistory.RedoCount);

        // Redo #1 & Redo #2 re-apply title then body accurately
        vm.RedoCommand.Execute(null);
        Assert.Equal("Draft Title v2", active.Title);
        Assert.Equal("Draft Title v2", vm.EditorTitle.Value);

        vm.RedoCommand.Execute(null);
        Assert.Equal(revisedBody, active.MarkdownBody);
        Assert.Equal(revisedBody, vm.EditorBody.Value);
        Assert.False(vm.RedoCommand.CanExecute(null));
    }

    [Fact]
    public void MacNotesViewModel_SetBrandAccent_ToggleTheme_AndToggleVisualStyle_ProduceCustomOklchTheme()
    {
        using var vm = new MacNotesViewModel();
        int themeChangedCount = 0;
        vm.ThemeChanged += () => themeChangedCount++;

        Assert.False(vm.IsDarkMode.Value);
        Assert.True(vm.UseLiquidGlass.Value);
        Assert.True(vm.CurrentTheme.HasCustomAccent);
        Assert.Equal(MacThemeMode.Light, vm.CurrentTheme.Mode);
        Assert.Equal(MacVisualStyle.LiquidGlass, vm.CurrentTheme.Style);

        MacColor purpleAccent = MacColor.FromHex("#AF52DE");
        vm.SetBrandAccent(purpleAccent);
        Assert.Equal(purpleAccent, vm.BrandAccent.Value);
        Assert.True(vm.CurrentTheme.HasCustomAccent);
        Assert.Equal(1, themeChangedCount);

        vm.ToggleTheme();
        Assert.True(vm.IsDarkMode.Value);
        Assert.True(vm.CurrentTheme.IsDark);
        Assert.Equal(MacThemeMode.Dark, vm.CurrentTheme.Mode);
        Assert.True(vm.CurrentTheme.HasCustomAccent);
        Assert.Equal(2, themeChangedCount);

        vm.ToggleVisualStyle();
        Assert.False(vm.UseLiquidGlass.Value);
        Assert.False(vm.CurrentTheme.IsLiquidGlass);
        Assert.Equal(MacVisualStyle.Classic, vm.CurrentTheme.Style);
        Assert.True(vm.CurrentTheme.HasCustomAccent);
        Assert.Equal(3, themeChangedCount);

        // Command round-trip back to Light + LiquidGlass
        vm.ToggleThemeCommand.Execute(null);
        vm.ToggleVisualStyleCommand.Execute(null);
        Assert.False(vm.CurrentTheme.IsDark);
        Assert.True(vm.CurrentTheme.IsLiquidGlass);
        Assert.True(vm.CurrentTheme.HasCustomAccent);
        Assert.Equal(5, themeChangedCount);
    }

    [Fact]
    public void MacNotesViewModel_ToggleLanguage_SwitchesBetweenEnglishAndSimplifiedChinese()
    {
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
        using var vm = new MacNotesViewModel();

        int langChangedCount = 0;
        vm.LanguageChanged += () => langChangedCount++;

        Assert.False(vm.IsChinese);
        Assert.Equal("Ready", vm.T("就绪", "Ready"));

        vm.ToggleLanguage();
        Assert.True(vm.IsChinese);
        Assert.Equal(MacLocalization.ChineseSimplified, MacLocalization.Current.CurrentLanguage);
        Assert.Equal("就绪", vm.T("就绪", "Ready"));
        Assert.Equal(1, langChangedCount);

        vm.ToggleLanguageCommand.Execute(null);
        Assert.False(vm.IsChinese);
        Assert.Equal(MacLocalization.English, MacLocalization.Current.CurrentLanguage);
        Assert.Equal("Ready", vm.T("就绪", "Ready"));
        Assert.Equal(2, langChangedCount);
    }

    // =========================================================================
    // 3. MacNotes Full Headless E2E Flows via MacUI.Sharp.Headless (7 tests)
    // =========================================================================

    [Fact]
    public void MacNotes_HeadlessLaunch_VisualTreeQueries_AndBalancedRecordingCanvas()
    {
        using var vm = new MacNotesViewModel();
        MacWindowRoot root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: true);

        using var session = MacTestSession.FromWindow(root, width: 1280f, height: 800f);

        MacToolbar? toolbar = session.FindByAutomationId<MacToolbar>("macnotes.toolbar");
        MacSidebar? sidebar = session.FindByAutomationId<MacSidebar>("macnotes.sidebar.folders");
        MacSearchField? searchField = session.FindByAutomationId<MacSearchField>("macnotes.input.search");
        MacListView? noteList = session.FindByAutomationId<MacListView>("macnotes.list.notes");
        MacTextField? titleField = session.FindByAutomationId<MacTextField>("macnotes.input.title");
        MacTagInput? tagInput = session.FindByAutomationId<MacTagInput>("macnotes.input.tags");
        MacCodeEditor? bodyEditor = session.FindByAutomationId<MacCodeEditor>("macnotes.editor.markdown");
        MacGridSplitter? splitter = session.FindByAutomationId<MacGridSplitter>("macnotes.splitter.editor");
        MacMarkdownView? markdownPreview = session.FindByAutomationId<MacMarkdownView>("macnotes.preview.markdown");
        MacStatusBar? statusBar = session.FindByAutomationId<MacStatusBar>("macnotes.statusbar");

        Assert.NotNull(toolbar);
        Assert.NotNull(sidebar);
        Assert.NotNull(searchField);
        Assert.NotNull(noteList);
        Assert.NotNull(titleField);
        Assert.NotNull(tagInput);
        Assert.NotNull(bodyEditor);
        Assert.NotNull(splitter);
        Assert.NotNull(markdownPreview);
        Assert.NotNull(statusBar);

        Assert.Equal(5, sidebar!.Items.Count);
        Assert.Equal(4, noteList!.Items.Count);
        Assert.Equal(5, statusBar!.Items.Count);
        Assert.NotNull(FindStatusBarItem(statusBar, "folder"));
        Assert.NotNull(FindStatusBarItem(statusBar, "words"));
        Assert.NotNull(FindStatusBarItem(statusBar, "message"));
        Assert.NotNull(FindStatusBarItem(statusBar, "save"));
        Assert.NotNull(FindStatusBarItem(statusBar, "version"));

        string[] expectedButtonIds =
        {
            "macnotes.btn.new",
            "macnotes.btn.pin",
            "macnotes.btn.delete",
            "macnotes.btn.undo",
            "macnotes.btn.redo",
            "macnotes.btn.preview",
            "macnotes.btn.theme",
            "macnotes.btn.lang",
            "macnotes.btn.popout",
            "macnotes.btn.style"
        };

        for (int i = 0; i < expectedButtonIds.Length; i++)
        {
            MacPushButton? btn = session.FindByAutomationId<MacPushButton>(expectedButtonIds[i]);
            Assert.NotNull(btn);
            Assert.False(btn!.Bounds.IsEmpty, "Expected non-empty bounds for " + expectedButtonIds[i]);
        }

        IReadOnlyList<MacPushButton> allButtons = session.FindAll<MacPushButton>();
        Assert.True(allButtons.Count >= expectedButtonIds.Length);

        RecordingCanvas canvas = session.RenderToRecordingCanvas();
        Assert.Equal(0, canvas.SaveDepth);
        Assert.NotEmpty(canvas.Records);
        AssertCanvasCoordinatesFinite(canvas);
    }

    [Fact]
    public void MacNotes_HeadlessE2E_ClickNew_TypeTitleAndMarkdownCodeBlock_UpdatesPreviewAndStatusBarWordCount()
    {
        using var vm = new MacNotesViewModel();
        MacWindowRoot root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: true);

        using var session = MacTestSession.FromWindow(root, width: 1280f, height: 800f);

        MacPushButton? newButton = session.FindByAutomationId<MacPushButton>("macnotes.btn.new");
        MacListView? noteList = session.FindByAutomationId<MacListView>("macnotes.list.notes");
        MacTextField? titleField = session.FindByAutomationId<MacTextField>("macnotes.input.title");
        MacCodeEditor? bodyEditor = session.FindByAutomationId<MacCodeEditor>("macnotes.editor.markdown");
        MacMarkdownView? preview = session.FindByAutomationId<MacMarkdownView>("macnotes.preview.markdown");
        MacStatusBar? statusBar = session.FindByAutomationId<MacStatusBar>("macnotes.statusbar");

        Assert.NotNull(newButton);
        Assert.NotNull(noteList);
        Assert.NotNull(titleField);
        Assert.NotNull(bodyEditor);
        Assert.NotNull(preview);
        Assert.NotNull(statusBar);

        Assert.Equal(4, vm.Store.Notes.Count);

        // Click New button in unified toolbar
        session.Click(newButton!);
        Assert.Equal(5, vm.Store.Notes.Count);
        Assert.Equal(5, noteList!.Items.Count);
        Assert.NotNull(vm.SelectedNote);

        // Edit note title via headless pointer + keyboard input
        session
            .Click(titleField!)
            .PressKey(MacKey.A, MacKeyModifiers.Control)
            .TypeText("Release Verification Plan");

        Assert.Equal("Release Verification Plan", titleField!.Text);
        Assert.Equal("Release Verification Plan", vm.SelectedNote!.Title);

        // Edit Markdown body with a heading and fenced C# code block via MacCodeEditor
        const string markdownSample =
            "# Release Plan\n\n" +
            "```csharp\n" +
            "var release = \"0.9.0-rc.3\";\n" +
            "```\n\n" +
            "Headless preview synced cleanly across panes";

        session
            .Click(bodyEditor!)
            .PressKey(MacKey.A, MacKeyModifiers.Control)
            .TypeText(markdownSample);

        Assert.Contains("var release = \"0.9.0-rc.3\";", preview!.Markdown, StringComparison.Ordinal);
        Assert.Contains("Headless preview synced cleanly across panes", preview.Markdown, StringComparison.Ordinal);
        Assert.True(preview.CodeBlockCount >= 1);
        Assert.Contains(preview.Blocks, b => b.Kind == MacMarkdownBlockKind.Heading1);
        Assert.Contains(preview.Blocks, b => b.Kind == MacMarkdownBlockKind.CodeBlock);

        int expectedWords = vm.SelectedNote.WordCount;
        Assert.True(expectedWords >= 10);

        MacStatusBarItem? wordItem = FindStatusBarItem(statusBar!, "words");
        Assert.NotNull(wordItem);
        Assert.Contains(
            expectedWords.ToString(CultureInfo.InvariantCulture) + " words",
            wordItem!.Text,
            StringComparison.Ordinal);

        RecordingCanvas canvas = session.RenderToRecordingCanvas();
        Assert.Equal(0, canvas.SaveDepth);
        AssertCanvasCoordinatesFinite(canvas);
    }

    [Fact]
    public void MacNotes_HeadlessE2E_SearchFilter_PreviewToggle_AndPinButton_UpdateWorkspaceCleanly()
    {
        using var vm = new MacNotesViewModel();
        MacWindowRoot root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: true);

        using var session = MacTestSession.FromWindow(root, width: 1280f, height: 800f);

        MacSearchField? searchField = session.FindByAutomationId<MacSearchField>("macnotes.input.search");
        MacListView? noteList = session.FindByAutomationId<MacListView>("macnotes.list.notes");
        MacPushButton? previewButton = session.FindByAutomationId<MacPushButton>("macnotes.btn.preview");
        MacPushButton? pinButton = session.FindByAutomationId<MacPushButton>("macnotes.btn.pin");
        MacMarkdownView? preview = session.FindByAutomationId<MacMarkdownView>("macnotes.preview.markdown");

        Assert.NotNull(searchField);
        Assert.NotNull(noteList);
        Assert.NotNull(previewButton);
        Assert.NotNull(pinButton);
        Assert.NotNull(preview);

        // Filter note list through live MacSearchField input
        session
            .Click(searchField!)
            .TypeText("Visual Polish");

        NoteDocument matched = Assert.Single(vm.VisibleNotes);
        Assert.Equal("sample-liquid-glass", matched.Id);
        Assert.Single(noteList!.Items);

        // Clear search filter and restore full sample list
        session
            .PressKey(MacKey.A, MacKeyModifiers.Control)
            .PressKey(MacKey.Backspace);

        Assert.Equal(4, vm.VisibleNotes.Count);
        Assert.Equal(4, noteList.Items.Count);

        // Toggle split preview visibility via toolbar button
        Assert.True(preview!.IsVisible);
        session.Click(previewButton!);
        Assert.False(vm.ShowSplitPreview.Value);
        Assert.False(preview.IsVisible);

        session.Click(previewButton!);
        Assert.True(vm.ShowSplitPreview.Value);
        Assert.True(preview.IsVisible);

        // Toggle pin status on the active note via toolbar button
        NoteDocument? activeBeforePin = vm.SelectedNote;
        Assert.NotNull(activeBeforePin);
        bool wasPinned = activeBeforePin!.IsPinned;

        session.Click(pinButton!);
        Assert.Equal(!wasPinned, activeBeforePin.IsPinned);

        RecordingCanvas canvas = session.RenderToRecordingCanvas();
        Assert.Equal(0, canvas.SaveDepth);
        AssertCanvasCoordinatesFinite(canvas);
    }

    [Fact]
    public void MacNotes_HeadlessE2E_ThemeAndStyleToggle_SkiaPngDiffConfirmsVisualChangeAndDeterminism()
    {
        using var vm = new MacNotesViewModel();
        MacWindowRoot root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: false);

        using var session = MacTestSession.FromWindow(root, width: 1024f, height: 680f, dpiScale: 1f);

        MacPushButton? themeButton = session.FindByAutomationId<MacPushButton>("macnotes.btn.theme");
        MacPushButton? styleButton = session.FindByAutomationId<MacPushButton>("macnotes.btn.style");
        Assert.NotNull(themeButton);
        Assert.NotNull(styleButton);

        Assert.False(root.Theme.IsDark);
        Assert.True(root.Theme.IsLiquidGlass);

        // Deterministic offscreen Skia PNG capture on Light LiquidGlass
        byte[] lightGlassPng1 = session.RenderToPngBytes();
        byte[] lightGlassPng2 = session.RenderToPngBytes();
        AssertValidPngHeader(lightGlassPng1);
        AssertValidPngHeader(lightGlassPng2);

        MacImageDiffResult identicalDiff = MacSnapshotAssert.ComparePngBytes(
            lightGlassPng1,
            lightGlassPng2,
            channelTolerance: 0);
        Assert.True(identicalDiff.DimensionsMatch);
        Assert.Equal(1024, identicalDiff.Width);
        Assert.Equal(680, identicalDiff.Height);
        Assert.Equal(0L, identicalDiff.DifferentPixels);
        Assert.True(identicalDiff.IsMatch(maxDifferentPixelRatio: 0.0, maxChannelDelta: 0));

        // Click theme toggle (Light -> Dark) and visual style toggle (LiquidGlass -> Classic)
        session
            .Click(themeButton!)
            .Click(styleButton!)
            .Layout();

        Assert.True(vm.IsDarkMode.Value);
        Assert.False(vm.UseLiquidGlass.Value);
        Assert.True(root.Theme.IsDark);
        Assert.Equal(MacVisualStyle.Classic, root.Theme.Style);

        byte[] darkClassicPng = session.RenderToPngBytes();
        AssertValidPngHeader(darkClassicPng);

        MacImageDiffResult themeDiff = MacSnapshotAssert.ComparePngBytes(
            lightGlassPng1,
            darkClassicPng,
            channelTolerance: 2,
            generateDiffImage: true);

        Assert.True(themeDiff.DimensionsMatch);
        Assert.True(themeDiff.DifferentPixels > 0L);
        Assert.True(themeDiff.DifferentPixelRatio > 0.25);
        Assert.True(themeDiff.MaxChannelDelta >= 40);
        Assert.False(themeDiff.IsMatch(maxDifferentPixelRatio: 0.05));
        AssertValidPngHeader(themeDiff.DiffPngBytes);
    }

    [Fact]
    public void MacNotes_HeadlessE2E_LanguageToggle_And_F12DevToolsOverlay_RenderBalanced()
    {
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
        using var vm = new MacNotesViewModel();
        MacWindowRoot root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: true);

        using var session = MacTestSession.FromWindow(root, width: 1280f, height: 800f);

        MacPushButton? langButton = session.FindByAutomationId<MacPushButton>("macnotes.btn.lang");
        MacPushButton? newButton = session.FindByAutomationId<MacPushButton>("macnotes.btn.new");
        MacSidebar? sidebar = session.FindByAutomationId<MacSidebar>("macnotes.sidebar.folders");

        Assert.NotNull(langButton);
        Assert.NotNull(newButton);
        Assert.NotNull(sidebar);

        Assert.False(vm.IsChinese);
        Assert.Equal("New", newButton!.Text);
        Assert.Equal("中", langButton!.Text);
        Assert.Equal("All Notes", FindSidebarItem(sidebar!, NoteStore.AllFolderId)?.Title);

        // Switch UI live from English -> Simplified Chinese
        session.Click(langButton);
        Assert.True(vm.IsChinese);
        Assert.Equal("新建", newButton.Text);
        Assert.Equal("EN", langButton.Text);
        Assert.Equal("全部笔记", FindSidebarItem(sidebar!, NoteStore.AllFolderId)?.Title);

        // Switch UI live back from Simplified Chinese -> English
        session.Click(langButton);
        Assert.False(vm.IsChinese);
        Assert.Equal("New", newButton.Text);
        Assert.Equal("中", langButton.Text);
        Assert.Equal("All Notes", FindSidebarItem(sidebar!, NoteStore.AllFolderId)?.Title);

        // Open built-in F12 DevTools overlay directly on MacNotes and verify balanced rendering
        MacDevToolsOverlay? devTools = root.DevToolsOverlay;
        Assert.NotNull(devTools);
        Assert.False(devTools!.IsOpen);

        session.PressKey(MacKey.F12);
        Assert.True(devTools.IsOpen);
        Assert.NotEmpty(devTools.LastVisualTree);

        RecordingCanvas devToolsCanvas = session.RenderToRecordingCanvas();
        Assert.Equal(0, devToolsCanvas.SaveDepth);
        Assert.NotEmpty(devToolsCanvas.Records);
        AssertCanvasCoordinatesFinite(devToolsCanvas);
        Assert.False(devTools.PanelBounds.IsEmpty);

        // Close DevTools cleanly via F12
        session.PressKey(MacKey.F12);
        Assert.False(devTools.IsOpen);
    }

    [Fact]
    public void MacNotes_HeadlessE2E_CreatePopoutNoteWindow_SyncsEditsThemeAndRendersBalanced()
    {
        using var vm = new MacNotesViewModel();
        NoteDocument? note = vm.SelectedNote;
        Assert.NotNull(note);

        MacWindowRoot popoutRoot = MacNotesWindowFactory.CreatePopoutNoteWindow(note!, vm);

        using var popoutSession = MacTestSession.FromWindow(popoutRoot, width: 860f, height: 620f);

        MacTextField? popoutTitle = popoutSession.FindByAutomationId<MacTextField>("macnotes.popout.input.title");
        MacCodeEditor? popoutEditor = popoutSession.FindByAutomationId<MacCodeEditor>("macnotes.popout.editor.markdown");
        MacMarkdownView? popoutPreview = popoutSession.FindByAutomationId<MacMarkdownView>("macnotes.popout.preview.markdown");
        MacPushButton? popoutPreviewToggle = popoutSession.FindByAutomationId<MacPushButton>("macnotes.popout.btn.preview");
        MacStatusBar? popoutStatus = popoutSession.FindByAutomationId<MacStatusBar>("macnotes.popout.statusbar");

        Assert.NotNull(popoutTitle);
        Assert.NotNull(popoutEditor);
        Assert.NotNull(popoutPreview);
        Assert.NotNull(popoutPreviewToggle);
        Assert.NotNull(popoutStatus);

        Assert.Equal(note!.Title, popoutTitle!.Text);
        Assert.Equal(note.MarkdownBody, popoutPreview!.Markdown);

        // Editing title inside popout window syncs back to shared NoteDocument & ViewModel
        popoutSession
            .Click(popoutTitle)
            .PressKey(MacKey.A, MacKeyModifiers.Control)
            .TypeText("Popout Window Synced Title");

        Assert.Equal("Popout Window Synced Title", note.Title);
        Assert.Equal("Popout Window Synced Title", vm.EditorTitle.Value);
        Assert.Equal("Popout Window Synced Title", popoutRoot.TitleBar.Title);
        Assert.True(vm.Store.HasUnsavedChanges);

        // Theme changes on shared ViewModel propagate live to secondary popout window
        vm.ToggleTheme();
        Assert.True(popoutRoot.Theme.IsDark);

        // Popout preview toggle hides and restores preview independently
        Assert.True(popoutPreview.IsVisible);
        popoutSession.Click(popoutPreviewToggle!);
        Assert.False(popoutPreview.IsVisible);
        popoutSession.Click(popoutPreviewToggle!);
        Assert.True(popoutPreview.IsVisible);

        RecordingCanvas canvas = popoutSession.RenderToRecordingCanvas();
        Assert.Equal(0, canvas.SaveDepth);
        Assert.NotEmpty(canvas.Records);
        AssertCanvasCoordinatesFinite(canvas);

        byte[] popoutPng = popoutSession.RenderToPngBytes();
        AssertValidPngHeader(popoutPng);
    }

    [Fact]
    public void MacNotes_AccessibilityTreeBuilder_ZeroCustomRoles_AndPopulatedVirtualSidebarAndListItems()
    {
        using var vm = new MacNotesViewModel();
        MacWindowRoot root = MacNotesWindowFactory.CreateWindow(vm, enableDevTools: true);

        using var session = MacTestSession.FromWindow(root, width: 1280f, height: 800f);
        RecordingCanvas canvas = session.RenderToRecordingCanvas();
        Assert.Equal(0, canvas.SaveDepth);

        var a11yBuilder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode treeRoot = a11yBuilder.BuildAccessibilityTree();

        var allNodes = new List<MacAccessibilityNode>(64);
        CollectAccessibilityNodes(treeRoot, allNodes);

        Assert.Equal(MacAccessibilityRole.Window, treeRoot.Role);
        Assert.DoesNotContain(allNodes, n => n.Role == MacAccessibilityRole.Custom);

        Assert.Contains(allNodes, n => n.Role == MacAccessibilityRole.Toolbar);
        Assert.Contains(allNodes, n => n.Role == MacAccessibilityRole.StatusBar);
        Assert.Contains(allNodes, n => n.Role == MacAccessibilityRole.Document);
        Assert.Contains(allNodes, n => n.Role == MacAccessibilityRole.TextBox);
        Assert.Contains(allNodes, n => n.Role == MacAccessibilityRole.Button);

        var listNodes = new List<MacAccessibilityNode>();
        for (int i = 0; i < allNodes.Count; i++)
        {
            if (allNodes[i].Role == MacAccessibilityRole.List)
                listNodes.Add(allNodes[i]);
        }

        // Both MacSidebar and MacListView expose populated virtual ListItem children
        Assert.True(listNodes.Count >= 2);
        for (int i = 0; i < listNodes.Count; i++)
        {
            Assert.Contains(listNodes[i].Children, c => c.Role == MacAccessibilityRole.ListItem);
        }

        Assert.Contains(allNodes, n => n.Role == MacAccessibilityRole.ListItem &&
            n.Name.IndexOf("All Notes", StringComparison.Ordinal) >= 0);
        Assert.Contains(allNodes, n => n.Role == MacAccessibilityRole.ListItem &&
            n.Name.IndexOf("Engineering", StringComparison.Ordinal) >= 0);
        Assert.Contains(allNodes, n => n.Role == MacAccessibilityRole.ListItem &&
            n.Name.IndexOf("Architecture & Release Notes", StringComparison.Ordinal) >= 0);
    }

    // =========================================================================
    // 4. Modular Demo & Bilingual Docs Integrity (3 tests)
    // =========================================================================

    [Fact]
    public void ModularDemo_ProStudioPage_FourPartialFiles_Under2000LinesEach_WithAllSectionBuildersIntact()
    {
        string repoRoot = ResolveRepositoryRoot();
        var combinedContent = new List<string>(ExpectedProStudioPartialFiles.Length);

        for (int i = 0; i < ExpectedProStudioPartialFiles.Length; i++)
        {
            string relativePath = ExpectedProStudioPartialFiles[i];
            string fullPath = ResolveRepoPath(repoRoot, relativePath);
            Assert.True(File.Exists(fullPath), "Expected modular partial file at: " + fullPath);

            string[] lines = File.ReadAllLines(fullPath);
            Assert.True(lines.Length > 50, "Expected non-trivial partial module: " + relativePath);
            Assert.True(
                lines.Length < 2000,
                relativePath + " exceeded modular 2,000-line ceiling with " + lines.Length.ToString(CultureInfo.InvariantCulture) + " lines.");

            string content = File.ReadAllText(fullPath);
            Assert.Contains("partial class ProStudioPage", content, StringComparison.Ordinal);
            Assert.DoesNotContain("渲染管线", content, StringComparison.Ordinal);
            Assert.DoesNotContain("Migration Guide", content, StringComparison.OrdinalIgnoreCase);

            combinedContent.Add(content);
        }

        // Verify all 12 section builder methods invoked by ProStudioPage.Build exist across the 4 partials
        for (int i = 0; i < ExpectedProStudioSectionBuilders.Length; i++)
        {
            string builderMethod = ExpectedProStudioSectionBuilders[i];
            string signature = "private static MacElement " + builderMethod + "(";
            bool declared = false;

            for (int f = 0; f < combinedContent.Count; f++)
            {
                if (combinedContent[f].IndexOf(signature, StringComparison.Ordinal) >= 0)
                {
                    declared = true;
                    break;
                }
            }

            Assert.True(declared, "Missing modular section builder declaration: " + signature);
        }
    }

    [Fact]
    public void BilingualDocs_AllEightEnglishMarkdownFiles_AndVitePressConfig_Exist_Valid_AndFreeOfForbiddenTerms()
    {
        string repoRoot = ResolveRepositoryRoot();

        for (int i = 0; i < ExpectedEnglishDocRelativePaths.Length; i++)
        {
            string relativePath = ExpectedEnglishDocRelativePaths[i];
            string fullPath = ResolveRepoPath(repoRoot, relativePath);
            Assert.True(File.Exists(fullPath), "Expected English documentation page at: " + fullPath);

            string content = File.ReadAllText(fullPath);
            Assert.False(string.IsNullOrWhiteSpace(content));
            Assert.True(content.Length > 500, "Expected substantial documentation content in: " + relativePath);
            Assert.DoesNotContain("渲染管线", content, StringComparison.Ordinal);
            Assert.DoesNotContain("Migration Guide", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<TargetFramework>netstandard2.0", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("<TargetFrameworks>netstandard2.0", content, StringComparison.OrdinalIgnoreCase);
        }

        string configPath = ResolveRepoPath(repoRoot, "docs/.vitepress/config.mts");
        Assert.True(File.Exists(configPath), "Expected VitePress config at: " + configPath);

        string configText = File.ReadAllText(configPath);
        Assert.Contains("ignoreDeadLinks: false", configText, StringComparison.Ordinal);
        Assert.Contains("locales:", configText, StringComparison.Ordinal);
        Assert.Contains("lang: 'zh-CN'", configText, StringComparison.Ordinal);
        Assert.Contains("lang: 'en-US'", configText, StringComparison.Ordinal);
        Assert.Contains("link: '/en/'", configText, StringComparison.Ordinal);
        Assert.Contains("/en/usage/getting-started", configText, StringComparison.Ordinal);
        Assert.Contains("/en/usage/controls-guide", configText, StringComparison.Ordinal);
        Assert.Contains("/en/usage/theming-and-liquid-glass", configText, StringComparison.Ordinal);
        Assert.Contains("/en/usage/headless-and-devtools", configText, StringComparison.Ordinal);
        Assert.Contains("/en/development/nativeaot-and-packaging", configText, StringComparison.Ordinal);
        Assert.Contains("/en/development/platforms-and-accessibility", configText, StringComparison.Ordinal);
        Assert.Contains("/en/help/faq-and-troubleshooting", configText, StringComparison.Ordinal);
        Assert.DoesNotContain("渲染管线", configText, StringComparison.Ordinal);
        Assert.DoesNotContain("Migration Guide", configText, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MacNotes_AssemblyAndSourceHygiene_ZeroNetStandardReferences_AndZeroForbiddenTerms()
    {
        Assembly macNotesAssembly = typeof(MacNotesWindowFactory).Assembly;
        AssemblyName[] referencedAssemblies = macNotesAssembly.GetReferencedAssemblies();

        for (int i = 0; i < referencedAssemblies.Length; i++)
        {
            string refName = referencedAssemblies[i].Name ?? string.Empty;
            Assert.DoesNotContain("netstandard", refName, StringComparison.OrdinalIgnoreCase);
        }

        string repoRoot = ResolveRepositoryRoot();
        string macNotesDir = ResolveRepoPath(repoRoot, "samples/MacNotes");
        string csprojPath = Path.Combine(macNotesDir, "MacNotes.csproj");
        Assert.True(File.Exists(csprojPath), "Expected MacNotes.csproj at: " + csprojPath);

        string csprojContent = File.ReadAllText(csprojPath);
        Assert.Contains("$(MacUITargetFrameworks)", csprojContent, StringComparison.Ordinal);
        Assert.Contains("MacUI.Sharp.Desktop.csproj", csprojContent, StringComparison.Ordinal);
        Assert.DoesNotContain("netstandard2.0", csprojContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Migration Guide", csprojContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("渲染管线", csprojContent, StringComparison.Ordinal);

        string[] sourceFiles = Directory.GetFiles(macNotesDir, "*.cs", SearchOption.AllDirectories);
        var auditedFiles = new List<string>();
        string binSegment = Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar;
        string objSegment = Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar;

        for (int i = 0; i < sourceFiles.Length; i++)
        {
            string file = sourceFiles[i];
            if (file.IndexOf(binSegment, StringComparison.OrdinalIgnoreCase) >= 0 ||
                file.IndexOf(objSegment, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }

            auditedFiles.Add(file);
            string content = File.ReadAllText(file);
            Assert.DoesNotContain("netstandard2.0", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Migration Guide", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("渲染管线", content, StringComparison.Ordinal);
        }

        Assert.True(auditedFiles.Count >= 5);
    }
}
