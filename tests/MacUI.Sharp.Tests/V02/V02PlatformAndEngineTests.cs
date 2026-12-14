using System.ComponentModel;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Input;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Linux;
using MacUI.Sharp.Platform;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Theme;
using MacUI.Sharp.Win32;
using Xunit;

namespace MacUI.Sharp.Tests.V02;

public sealed class V02PlatformAndEngineTests : IDisposable
{
    public V02PlatformAndEngineTests()
    {
        ResetStaticState();
    }

    public void Dispose()
    {
        ResetStaticState();
    }

    private static void ResetStaticState()
    {
        MacWindowManager.CloseAll();
        MacWindowManager.UnbindHost();
        MacFileDialog.ClearProvider();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacEventHub.Clear();
        MacUIContext.Clear();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
    }

    // -------------------------------------------------------------------------
    // 1. Dirty-Rect Partial Repaint
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDirtyRectTracker_UnitesCoalescesClampsAndPromotesOverFullThreshold()
    {
        var tracker = new MacDirtyRectTracker();
        var viewport = new MacSize(1000f, 800f);

        Assert.False(tracker.HasDirtyRegion);
        Assert.False(tracker.IsFullDirty);
        Assert.True(tracker.DirtyBounds.IsEmpty);
        Assert.Null(tracker.ConsumeDirtyRect(viewport));

        // Empty and non-finite rectangles are safely ignored
        tracker.MarkDirty(MacRect.Empty);
        tracker.MarkDirty(new MacRect(float.NaN, 10f, 40f, 40f));
        tracker.MarkDirty(new MacRect(0f, 0f, float.PositiveInfinity, 40f));
        Assert.False(tracker.HasDirtyRegion);

        // Two small invalidations coalesce into their exact bounding union
        tracker.MarkDirty(new MacRect(20f, 30f, 60f, 40f));
        tracker.MarkDirty(new MacRect(100f, 50f, 50f, 60f));
        Assert.True(tracker.HasDirtyRegion);
        Assert.False(tracker.IsFullDirty);
        Assert.Equal(new MacRect(20f, 30f, 130f, 80f), tracker.DirtyBounds);

        // Consuming returns clamped partial rect and clears tracker
        MacRect? consumed = tracker.ConsumeDirtyRect(viewport, fullRepaintThreshold: 0.65f);
        Assert.True(consumed.HasValue);
        Assert.Equal(new MacRect(20f, 30f, 130f, 80f), consumed!.Value);
        Assert.False(tracker.HasDirtyRegion);

        // Out-of-viewport partial rect is clamped cleanly to viewport bounds
        tracker.MarkDirty(new MacRect(-50f, -20f, 150f, 120f));
        MacRect? clamped = tracker.ConsumeDirtyRect(viewport, fullRepaintThreshold: 0.65f);
        Assert.True(clamped.HasValue);
        Assert.Equal(new MacRect(0f, 0f, 100f, 100f), clamped!.Value);

        // Large damaged area exceeding threshold promotes to full repaint (returns null)
        tracker.MarkDirty(new MacRect(0f, 0f, 900f, 700f)); // 630,000 / 800,000 = 78.75% >= 65%
        Assert.Null(tracker.ConsumeDirtyRect(viewport, fullRepaintThreshold: 0.65f));
        Assert.False(tracker.HasDirtyRegion);

        // MarkFullDirty discards partial bounds and ignores subsequent partial marks
        tracker.MarkDirty(new MacRect(10f, 10f, 20f, 20f));
        tracker.MarkFullDirty();
        Assert.True(tracker.HasDirtyRegion);
        Assert.True(tracker.IsFullDirty);
        Assert.True(tracker.DirtyBounds.IsEmpty);
        tracker.MarkDirty(new MacRect(50f, 50f, 20f, 20f));
        Assert.True(tracker.IsFullDirty);
        Assert.Null(tracker.ConsumeDirtyRect(viewport));
    }

    [Fact]
    public void MacWindowRoot_PartialRepaintClipsSmallUpdatesAndFallsBackToFullRepaintOnResizeThemeOrDisable()
    {
        var button = new MacPushButton("Apply") { Width = 100f, Height = 32f };
        var stack = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(24f)
        };
        stack.AddChild(button);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        var canvas = new RecordingCanvas();
        var viewport = new MacSize(800f, 600f);

        Assert.True(root.EnablePartialRepaint);
        Assert.Equal(0, root.PartialRepaintFrameCount);

        // First frame always performs a full repaint
        root.RenderToCanvas(canvas, viewport);
        Assert.False(root.LastFrameWasPartialRepaint);
        Assert.Equal(0, root.PartialRepaintFrameCount);
        Assert.Equal(new MacRect(0f, 0f, 800f, 600f), root.LastFrameDirtyRect);
        Assert.Equal(0, canvas.SaveDepth);

        // Small child visual invalidation triggers clipped partial repaint without full Clear
        canvas.Reset();
        button.InvalidateVisual();
        root.RenderToCanvas(canvas, viewport);

        Assert.True(root.LastFrameWasPartialRepaint);
        Assert.Equal(1, root.PartialRepaintFrameCount);
        Assert.True(root.LastFrameDirtyRect.HasValue);
        MacRect dirtyRect = root.LastFrameDirtyRect!.Value;
        Assert.True(dirtyRect.Width < viewport.Width && dirtyRect.Height < viewport.Height);
        Assert.True(dirtyRect.Contains(button.Bounds.Center));
        Assert.False(canvas.HasCommand("Clear"));
        Assert.True(canvas.HasCommand("ClipRect"));
        Assert.Equal(0, canvas.SaveDepth);

        // Disabling EnablePartialRepaint forces full repaint even for small invalidations
        root.EnablePartialRepaint = false;
        canvas.Reset();
        button.InvalidateVisual();
        root.RenderToCanvas(canvas, viewport);

        Assert.False(root.LastFrameWasPartialRepaint);
        Assert.Equal(1, root.PartialRepaintFrameCount);
        Assert.True(canvas.HasCommand("Clear"));

        // Re-enabling allows partial repaint again
        root.EnablePartialRepaint = true;
        canvas.Reset();
        button.InvalidateVisual();
        root.RenderToCanvas(canvas, viewport);
        Assert.True(root.LastFrameWasPartialRepaint);
        Assert.Equal(2, root.PartialRepaintFrameCount);

        // Viewport resize triggers full repaint
        canvas.Reset();
        root.RenderToCanvas(canvas, new MacSize(900f, 620f));
        Assert.False(root.LastFrameWasPartialRepaint);
        Assert.Equal(2, root.PartialRepaintFrameCount);
        Assert.Equal(new MacRect(0f, 0f, 900f, 620f), root.LastFrameDirtyRect);

        // Theme change triggers full repaint
        canvas.Reset();
        root.Theme = MacTheme.Dark();
        root.RenderToCanvas(canvas, new MacSize(900f, 620f));
        Assert.False(root.LastFrameWasPartialRepaint);
        Assert.Equal(2, root.PartialRepaintFrameCount);
    }

    [Fact]
    public void MacWindowRoot_PartialRepaint_AutomaticallyUsesFullFrameOnMultiBufferedGpuBackends()
    {
        // Only single-buffer CPU Software preserves previous frame pixels across presents.
        Assert.True(MacWindowRoot.SupportsPreservedBackBuffer(RenderBackendType.Software));
        Assert.False(MacWindowRoot.SupportsPreservedBackBuffer(RenderBackendType.AngleEgl));
        Assert.False(MacWindowRoot.SupportsPreservedBackBuffer(RenderBackendType.Wgl));
        Assert.False(MacWindowRoot.SupportsPreservedBackBuffer(RenderBackendType.Egl));
        Assert.False(MacWindowRoot.SupportsPreservedBackBuffer(RenderBackendType.Glx));
        Assert.False(MacWindowRoot.SupportsPreservedBackBuffer(RenderBackendType.Vulkan));
        Assert.False(MacWindowRoot.SupportsPreservedBackBuffer(RenderBackendType.WaylandEgl));
        Assert.False(MacWindowRoot.SupportsPreservedBackBuffer(RenderBackendType.WaylandShm));

        var button = new MacPushButton("Toggle") { Width = 100f, Height = 32f };
        var stack = new MacStackPanel(MacOrientation.Vertical, 12f) { Padding = new MacThickness(24f) };
        stack.AddChild(button);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        var gpuWindow = new TestPlatformWindow { ActiveBackendOverride = RenderBackendType.Wgl };
        root.AttachPlatformWindow(gpuWindow);
        Assert.False(root.SupportsPartialRepaint);

        var canvas = new RecordingCanvas();
        var viewport = new MacSize(800f, 600f);

        // First frame (full)
        root.RenderToCanvas(canvas, viewport);
        Assert.False(root.LastFrameWasPartialRepaint);

        // Second frame with small child invalidation on multi-buffered GPU swap chain MUST render a full frame
        // with Clear so the alternate swap-chain back buffer never displays stale pixels or strobes/flickers.
        canvas.Reset();
        button.InvalidateVisual();
        root.RenderToCanvas(canvas, viewport);
        Assert.False(root.LastFrameWasPartialRepaint);
        Assert.Equal(0, root.PartialRepaintFrameCount);
        Assert.True(canvas.HasCommand("Clear"));

        // Switching to single-buffer Software surface safely re-enables dirty-rect partial repaint.
        gpuWindow.ActiveBackendOverride = RenderBackendType.Software;
        Assert.True(root.SupportsPartialRepaint);
        canvas.Reset();
        button.InvalidateVisual();
        root.RenderToCanvas(canvas, viewport);
        Assert.True(root.LastFrameWasPartialRepaint);
        Assert.Equal(1, root.PartialRepaintFrameCount);
        Assert.False(canvas.HasCommand("Clear"));
    }

    // -------------------------------------------------------------------------
    // 2. Global Hotkey Manager & Keyboard Focus Cycling
    // -------------------------------------------------------------------------

    [Fact]
    public void MacHotkeyManager_RegisterDispatchDuplicateReplaceUnregisterAndDisposeWorkCleanly()
    {
        var manager = new MacHotkeyManager();
        Assert.Equal(0, manager.RegisteredCount);

        Assert.Throws<ArgumentNullException>(() => manager.Register(MacKey.S, MacKeyModifiers.Control, null!));
        Assert.Throws<ArgumentException>(() => manager.Register(MacKeyGesture.Empty, () => { }));

        int saveCount = 0;
        int replacedSaveCount = 0;
        int secondaryCount = 0;

        IDisposable handle1 = manager.Register(MacKey.S, MacKeyModifiers.Control, () => saveCount++, id: "save");
        Assert.Equal(1, manager.RegisteredCount);

        // Dispatch matching shortcut
        var saveEvent = new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control);
        Assert.True(manager.TryHandle(saveEvent));
        Assert.True(saveEvent.Handled);
        Assert.Equal(1, saveCount);

        // Already-handled event is ignored
        Assert.False(manager.TryHandle(saveEvent));
        Assert.Equal(1, saveCount);

        // Non-matching modifiers do not dispatch
        var wrongMods = new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Shift);
        Assert.False(manager.TryHandle(wrongMods));
        Assert.False(wrongMods.Handled);

        // Re-registering with the same ID replaces previous handler
        using IDisposable handleReplaced = manager.Register(MacKey.S, MacKeyModifiers.Control, () => replacedSaveCount++, id: "save");
        Assert.Equal(1, manager.RegisteredCount);

        // Disposing superseded handle must not remove the newer registration
        handle1.Dispose();
        Assert.Equal(1, manager.RegisteredCount);

        var saveEvent2 = new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control);
        Assert.True(manager.TryHandle(saveEvent2));
        Assert.Equal(1, saveCount);
        Assert.Equal(1, replacedSaveCount);

        // Registering same gesture with a distinct ID shadows the older entry until disposed
        IDisposable shadowHandle = manager.Register(new MacKeyGesture(MacKey.S, MacKeyModifiers.Control), () => secondaryCount++, id: "save-shadow");
        Assert.Equal(2, manager.RegisteredCount);
        Assert.True(manager.TryHandle(new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control)));
        Assert.Equal(1, secondaryCount);
        Assert.Equal(1, replacedSaveCount);

        // Disposing shadow restores previous registration deterministically (and idempotently)
        shadowHandle.Dispose();
        shadowHandle.Dispose();
        Assert.Equal(1, manager.RegisteredCount);
        Assert.True(manager.TryHandle(new MacKeyEventArgs(MacKey.S, MacKeyModifiers.Control)));
        Assert.Equal(2, replacedSaveCount);

        // Explicit Unregister by ID
        Assert.True(manager.Unregister("save"));
        Assert.False(manager.Unregister("save"));
        Assert.Equal(0, manager.RegisteredCount);

        // Clear removes all remaining bindings
        manager.Register(MacKey.F5, MacKeyModifiers.None, () => { });
        manager.Register(MacKey.K, MacKeyModifiers.Control, () => { });
        Assert.Equal(2, manager.RegisteredCount);
        manager.Clear();
        Assert.Equal(0, manager.RegisteredCount);
    }

    [Fact]
    public void MacWindowRoot_HandleKeyDownDispatchesHotkeysAndCyclesFocusWithTabAndShiftTab()
    {
        var field = new MacTextField("Search");
        var button = new MacPushButton("Run");
        var checkBox = new MacCheckBox("Verbose");

        var panel = new MacStackPanel(MacOrientation.Vertical, 10f).AddRange(field, button, checkBox);
        var root = new MacWindowRoot(MacTheme.Light()) { Content = panel };
        var window = new TestPlatformWindow();
        root.AttachPlatformWindow(window);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 400f));

        int paletteHits = 0;
        int refreshHits = 0;
        int bareKeyHits = 0;

        using IDisposable subPalette = root.Hotkeys.Register(MacKey.K, MacKeyModifiers.Control, () => paletteHits++);
        using IDisposable subRefresh = root.Hotkeys.Register(MacKey.F5, MacKeyModifiers.None, () => refreshHits++);
        using IDisposable subBare = root.Hotkeys.Register(MacKey.J, MacKeyModifiers.None, () => bareKeyHits++);

        // Tab cycles forward: field -> button -> checkBox -> wraps back to field
        var tab1 = new MacKeyEventArgs(MacKey.Tab);
        window.RaiseKeyDown(tab1);
        Assert.True(tab1.Handled);
        Assert.Same(field, root.FocusManager.FocusedElement);

        // While text field is focused, bare letter hotkey must NOT hijack text typing,
        // whereas Ctrl+K and F5 global triggers still execute!
        var bareJ = new MacKeyEventArgs(MacKey.J, MacKeyModifiers.None);
        window.RaiseKeyDown(bareJ);
        Assert.Equal(0, bareKeyHits);

        var ctrlK = new MacKeyEventArgs(MacKey.K, MacKeyModifiers.Control);
        window.RaiseKeyDown(ctrlK);
        Assert.True(ctrlK.Handled);
        Assert.Equal(1, paletteHits);

        var f5 = new MacKeyEventArgs(MacKey.F5, MacKeyModifiers.None);
        window.RaiseKeyDown(f5);
        Assert.True(f5.Handled);
        Assert.Equal(1, refreshHits);

        // Advance Tab through remaining focusable controls
        window.RaiseKeyDown(new MacKeyEventArgs(MacKey.Tab));
        Assert.Same(button, root.FocusManager.FocusedElement);

        // With button focused (non-text-input), bare hotkey fires cleanly
        var bareJOnButton = new MacKeyEventArgs(MacKey.J, MacKeyModifiers.None);
        window.RaiseKeyDown(bareJOnButton);
        Assert.True(bareJOnButton.Handled);
        Assert.Equal(1, bareKeyHits);

        window.RaiseKeyDown(new MacKeyEventArgs(MacKey.Tab));
        Assert.Same(checkBox, root.FocusManager.FocusedElement);

        // Wrap around forward
        window.RaiseKeyDown(new MacKeyEventArgs(MacKey.Tab));
        Assert.Same(field, root.FocusManager.FocusedElement);

        // Shift+Tab cycles backward and wraps to last focusable control
        var shiftTab1 = new MacKeyEventArgs(MacKey.Tab, MacKeyModifiers.Shift);
        window.RaiseKeyDown(shiftTab1);
        Assert.True(shiftTab1.Handled);
        Assert.Same(checkBox, root.FocusManager.FocusedElement);

        window.RaiseKeyDown(new MacKeyEventArgs(MacKey.Tab, MacKeyModifiers.Shift));
        Assert.Same(button, root.FocusManager.FocusedElement);
    }

    // -------------------------------------------------------------------------
    // 3. OS Native File Dialogs & Win32 / Linux Pure Parsing Helpers
    // -------------------------------------------------------------------------

    [Fact]
    public async Task MacFileDialog_DegradesSafelyWhenUnregisteredAndDelegatesSyncAndAsyncToProvider()
    {
        MacFileDialog.ClearProvider();
        Assert.False(MacFileDialog.HasProvider);

        // Safe Cancelled fallback when no provider is registered
        MacFileDialogResult fallbackOpen = MacFileDialog.OpenFile("Open");
        Assert.False(fallbackOpen.Confirmed);
        Assert.Empty(fallbackOpen.Paths);
        Assert.Null(fallbackOpen.FirstPath);

        Assert.False(MacFileDialog.OpenFiles(new MacOpenFileOptions { AllowMultiple = true }).Confirmed);
        Assert.False(MacFileDialog.SaveFile("Save", "report.pdf").Confirmed);
        Assert.False(MacFileDialog.OpenFolder("Pick Folder").Confirmed);
        Assert.False((await MacFileDialog.OpenFileAsync("Open Async")).Confirmed);
        Assert.False((await MacFileDialog.SaveFileAsync("Save Async")).Confirmed);
        Assert.False((await MacFileDialog.OpenFolderAsync("Folder Async")).Confirmed);

        var mockProvider = new MockFileDialogProvider
        {
            NextOpenResult = new MacFileDialogResult(true, new[] { "/docs/readme.md", "/docs/spec.md" }),
            NextSaveResult = new MacFileDialogResult(true, new[] { "/exports/archive.zip" }),
            NextFolderResult = new MacFileDialogResult(true, new[] { "/projects/workspace" })
        };

        var activeWindow = new TestPlatformWindow { FakeNativeHandle = new IntPtr(0x7777) };
        var activeRoot = new MacWindowRoot();
        using IDisposable uiScope = MacUIContext.Register(activeRoot, window: activeWindow);

        MacFileDialog.RegisterProvider(mockProvider);
        Assert.True(MacFileDialog.HasProvider);

        var filters = new[] { new MacFileDialogFilter("Markdown", "md", "markdown") };

        MacFileDialogResult singleOpen = MacFileDialog.OpenFile("Choose Doc", filters, "/docs");
        Assert.True(singleOpen.Confirmed);
        Assert.Equal("/docs/readme.md", singleOpen.FirstPath);
        Assert.NotNull(mockProvider.LastOpenOptions);
        Assert.False(mockProvider.LastOpenOptions!.AllowMultiple);
        Assert.Equal("Choose Doc", mockProvider.LastOpenOptions.Title);
        Assert.Equal(new IntPtr(0x7777), mockProvider.LastOpenOptions.OwnerHandle);

        MacFileDialogResult multiOpen = MacFileDialog.OpenFiles(new MacOpenFileOptions
        {
            Title = "Choose Many",
            AllowMultiple = true,
            Filters = filters
        });
        Assert.True(multiOpen.Confirmed);
        Assert.Equal(2, multiOpen.Paths.Count);
        Assert.True(mockProvider.LastOpenOptions!.AllowMultiple);

        MacFileDialogResult saved = MacFileDialog.SaveFile("Export", "archive", filters, "zip", "/exports");
        Assert.True(saved.Confirmed);
        Assert.Equal("/exports/archive.zip", saved.FirstPath);
        Assert.Equal("archive", mockProvider.LastSaveOptions!.SuggestedFileName);
        Assert.Equal("zip", mockProvider.LastSaveOptions.DefaultExtension);

        MacFileDialogResult folder = MacFileDialog.OpenFolder("Select Workspace", "/projects");
        Assert.True(folder.Confirmed);
        Assert.Equal("/projects/workspace", folder.FirstPath);

        // Async variants
        MacFileDialogResult openAsync = await MacFileDialog.OpenFileAsync("Async Open");
        MacFileDialogResult saveAsync = await MacFileDialog.SaveFileAsync("Async Save", "out.txt");
        MacFileDialogResult folderAsync = await MacFileDialog.OpenFolderAsync("Async Folder");

        Assert.True(openAsync.Confirmed);
        Assert.True(saveAsync.Confirmed);
        Assert.True(folderAsync.Confirmed);
    }

    [Fact]
    public void Win32AndLinuxFileDialogHelpers_BuildFiltersParseBuffersAndDecodeUtf8FileUris()
    {
        // Win32 filter string construction
        Assert.Equal("All Files (*.*)\0*.*\0\0", Win32FileDialogProvider.BuildFilterString(null));
        string win32Filter = Win32FileDialogProvider.BuildFilterString(new[]
        {
            new MacFileDialogFilter("Images", "png", ".jpg", "*.webp", "PNG"),
            new MacFileDialogFilter("All (*.*)", "*")
        });
        Assert.Equal("Images (*.png;*.jpg;*.webp)\0*.png;*.jpg;*.webp\0All (*.*)\0*.*\0\0", win32Filter);

        // Win32 single-file and multi-select buffer parsing
        Assert.Empty(Win32FileDialogProvider.ParseOpenFileBuffer(null));
        Assert.Empty(Win32FileDialogProvider.ParseOpenFileBuffer("\0\0"));

        IReadOnlyList<string> singleWin = Win32FileDialogProvider.ParseOpenFileBuffer("C:\\Projects\\MacUI\\app.cs\0\0");
        Assert.Single(singleWin);
        Assert.Equal("C:\\Projects\\MacUI\\app.cs", singleWin[0]);

        IReadOnlyList<string> multiWin = Win32FileDialogProvider.ParseOpenFileBuffer(
            "C:\\Projects\\Images\0hero.png\0icon.svg\0\0stale_garbage");
        Assert.Equal(2, multiWin.Count);
        Assert.Equal("C:\\Projects\\Images\\hero.png", multiWin[0]);
        Assert.Equal("C:\\Projects\\Images\\icon.svg", multiWin[1]);

        IReadOnlyList<string> rootDriveMulti = Win32FileDialogProvider.ParseOpenFileBuffer("C:\\\0a.txt\0b.txt\0\0");
        Assert.Equal(new[] { "C:\\a.txt", "C:\\b.txt" }, rootDriveMulti);

        // Linux Zenity CLI args generation
        IReadOnlyList<string> openArgs = LinuxFileDialogProvider.BuildZenityArgs(new MacOpenFileOptions
        {
            Title = "Select Assets",
            InitialDirectory = "/home/dev/assets",
            AllowMultiple = true,
            Filters = new[] { new MacFileDialogFilter("Images", "png", ".jpg") }
        });
        Assert.Contains("--file-selection", openArgs);
        Assert.Contains("--title=Select Assets", openArgs);
        Assert.Contains("--multiple", openArgs);
        Assert.Contains("--separator=\n", openArgs);
        Assert.Contains("--filename=/home/dev/assets/", openArgs);
        Assert.Contains("--file-filter=Images | *.png *.jpg", openArgs);

        IReadOnlyList<string> saveArgs = LinuxFileDialogProvider.BuildZenityArgs(new MacSaveFileOptions
        {
            Title = "Save Document",
            InitialDirectory = "/home/dev",
            SuggestedFileName = "notes",
            DefaultExtension = ".md"
        });
        Assert.Contains("--save", saveArgs);
        Assert.Contains("--confirm-overwrite", saveArgs);
        Assert.Contains("--filename=/home/dev/notes.md", saveArgs);

        IReadOnlyList<string> folderArgs = LinuxFileDialogProvider.BuildZenityArgs(new MacFolderPickerOptions
        {
            Title = "Choose Folder",
            InitialDirectory = "/opt/data"
        });
        Assert.Contains("--directory", folderArgs);
        Assert.Contains("--filename=/opt/data/", folderArgs);

        // Linux newline-separated output parser
        IReadOnlyList<string> parsedLines = LinuxFileDialogProvider.ParseNewlineSeparatedPaths(
            "  /home/user/a.png \r\n\n/home/user/b.jpg\n");
        Assert.Equal(new[] { "/home/user/a.png", "/home/user/b.jpg" }, parsedLines);

        // Linux RFC-8089 file:// URI list decoding including UTF-8 percent-encoded CJK paths
        string uriPayload =
            "# comment line to ignore\r\n" +
            "file:///tmp/%E4%B8%AD%E6%96%87/My%20Report.pdf\r\n" +
            "file://localhost/var/log/macui.log\r\n" +
            "https://example.com/ignored.txt\r\n";

        IReadOnlyList<string> decodedUris = LinuxFileDialogProvider.DecodeFileUriList(uriPayload);
        Assert.Equal(2, decodedUris.Count);
        Assert.Equal("/tmp/中文/My Report.pdf", decodedUris[0]);
        Assert.Equal("/var/log/macui.log", decodedUris[1]);
    }

    // -------------------------------------------------------------------------
    // 4. OS File Drag & Drop Routing
    // -------------------------------------------------------------------------

    [Fact]
    public void PlatformFilesDropped_HitTestsAndBubblesToMacFileUploadDragger()
    {
        var dragger = new MacFileUploadDragger("Drop assets here");
        var container = new MacStackPanel(MacOrientation.Vertical, 12f)
        {
            Padding = new MacThickness(24f)
        };
        container.AddChild(dragger);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = container };
        var window = new TestPlatformWindow();
        root.AttachPlatformWindow(window);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 480f));

        Assert.False(dragger.Bounds.IsEmpty);

        var addedBatches = new List<IReadOnlyList<string>>();
        var windowDrops = new List<MacFileDropEventArgs>();
        dragger.FilesAdded += files => addedBatches.Add(files);
        root.FilesDropped += args => windowDrops.Add(args);

        // Drop outside dragger (in title bar) should not be handled by dragger
        var outsideDrop = new MacFileDropEventArgs(new MacPoint(10f, 10f), new[] { "/tmp/ignored.txt" });
        window.RaiseFilesDropped(outsideDrop);
        Assert.False(outsideDrop.Handled);
        Assert.Empty(dragger.Files);
        Assert.Empty(addedBatches);
        Assert.Single(windowDrops);

        // Drop directly onto dragger hit-tests, adds files, raises FilesAdded, and marks e.Handled = true
        var droppedPaths = new[] { "/tmp/design.png", "/tmp/中文文档.pdf" };
        var insideDrop = new MacFileDropEventArgs(dragger.Bounds.Center, droppedPaths);
        window.RaiseFilesDropped(insideDrop);

        Assert.True(insideDrop.Handled);
        Assert.Equal(2, dragger.Files.Count);
        Assert.Equal("/tmp/design.png", dragger.Files[0]);
        Assert.Equal("/tmp/中文文档.pdf", dragger.Files[1]);
        Assert.Single(addedBatches);
        Assert.Equal(2, addedBatches[0].Count);
        Assert.Equal(2, windowDrops.Count);
        Assert.Same(insideDrop, windowDrops[1]);
    }

    // -------------------------------------------------------------------------
    // 5. Cancellable Window Closing, System Theme Follow & Backdrop Sync
    // -------------------------------------------------------------------------

    [Fact]
    public void WindowClosingCancellation_FollowSystemTheme_BackdropSyncAndPlatformParsersWorkCleanly()
    {
        var root1 = new MacWindowRoot(MacTheme.Light());
        var root2 = new MacWindowRoot(MacTheme.Light());
        var win1 = new TestPlatformWindow();
        var win2 = new TestPlatformWindow();

        root1.AttachPlatformWindow(win1);
        root2.AttachPlatformWindow(win2);

        using IDisposable cfg1 = MacConfig.AttachWindow(root1, win1);
        using IDisposable cfg2 = MacConfig.AttachWindow(root2, win2);

        // 1. FollowSystemTheme reacting to SystemThemeChanged while windows are open
        Assert.False(MacConfig.FollowSystemTheme);
        Assert.False(MacConfig.IsDark);

        win1.RaiseSystemThemeChanged(MacThemeMode.Dark);
        Assert.False(MacConfig.IsDark);
        Assert.False(root1.Theme.IsDark);

        MacConfig.FollowSystemTheme = true;
        win1.RaiseSystemThemeChanged(MacThemeMode.Dark);
        Assert.True(MacConfig.IsDark);
        Assert.True(root1.Theme.IsDark);
        Assert.True(root2.Theme.IsDark);

        win1.RaiseSystemThemeChanged(MacThemeMode.Light);
        Assert.False(MacConfig.IsDark);
        Assert.False(root1.Theme.IsDark);
        Assert.False(root2.Theme.IsDark);

        // 2. Backdrop sync across all attached windows + icon & taskbar progress forwarding
        var observedBackdrops = new List<MacWindowBackdropType>();
        Action<MacWindowBackdropType> onBackdrop = b => observedBackdrops.Add(b);
        MacConfig.BackdropChanged += onBackdrop;
        try
        {
            MacConfig.SetBackdrop(MacWindowBackdropType.Mica);
            Assert.Equal(MacWindowBackdropType.Mica, MacConfig.Backdrop);
            Assert.Equal(MacWindowBackdropType.Mica, root1.Backdrop);
            Assert.Equal(MacWindowBackdropType.Mica, root2.Backdrop);
            Assert.Equal(MacWindowBackdropType.Mica, win1.LastBackdrop);
            Assert.Equal(MacWindowBackdropType.Mica, win2.LastBackdrop);
            Assert.Single(observedBackdrops);
            Assert.Equal(MacWindowBackdropType.Mica, observedBackdrops[0]);
        }
        finally
        {
            MacConfig.BackdropChanged -= onBackdrop;
        }

        MacImageSource sampleIcon = MacImageSource.CreateGradientBitmap(16, 16, MacColor.FromHex("#007AFF"), MacColor.FromHex("#34C759"));
        root1.SetWindowIcon(sampleIcon);
        Assert.Same(sampleIcon, win1.LastWindowIcon);

        root1.SetTaskbarProgress(MacTaskbarProgressState.Normal, 1.75);
        Assert.Equal(MacTaskbarProgressState.Normal, win1.LastTaskbarState);
        Assert.Equal(1.0, win1.LastTaskbarProgress, precision: 3);

        // 3. Cancellable Window Closing (and verifying automatic DetachPlatformWindow on close)
        bool blockClose = true;
        int closingCalls = 0;
        int closedCalls = 0;

        root1.Closing += e =>
        {
            closingCalls++;
            if (blockClose)
                e.Cancel = true;
        };
        win1.Closed += () => closedCalls++;

        win1.Close();
        Assert.Equal(1, closingCalls);
        Assert.Equal(0, closedCalls);
        Assert.Same(win1, root1.AttachedWindow);

        blockClose = false;
        win1.Close();
        Assert.Equal(2, closingCalls);
        Assert.Equal(1, closedCalls);
        Assert.Null(root1.AttachedWindow);

        // 4. Platform theme interpretation helpers (Win32 & Linux)
        Assert.Equal(MacThemeMode.Dark, Win32SystemThemeProvider.InterpretAppsUseLightThemeValue(0));
        Assert.Equal(MacThemeMode.Light, Win32SystemThemeProvider.InterpretAppsUseLightThemeValue(1));

        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseGtkThemeMode("Adwaita:dark"));
        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseGtkThemeMode("Breeze-Dark"));
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.ParseGtkThemeMode("'Adwaita:light'"));
        Assert.Null(LinuxSystemThemeProvider.ParseGtkThemeMode("Adwaita"));
        Assert.Null(LinuxSystemThemeProvider.ParseGtkThemeMode(""));

        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseGSettingsColorScheme("'prefer-dark'\n"));
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.ParseGSettingsColorScheme("'prefer-light'"));
        Assert.Null(LinuxSystemThemeProvider.ParseGSettingsColorScheme("'default'"));

        Assert.Equal(MacThemeMode.Dark, LinuxSystemThemeProvider.ParseDbusPortalColorScheme(
            "method return time=1.0 sender=:1.12 -> destination=:1.99\n   variant       variant          uint32 1"));
        Assert.Equal(MacThemeMode.Light, LinuxSystemThemeProvider.ParseDbusPortalColorScheme("variant uint32 2"));
        Assert.Null(LinuxSystemThemeProvider.ParseDbusPortalColorScheme("variant uint32 0"));
        Assert.Null(LinuxSystemThemeProvider.ParseDbusPortalColorScheme(null));
    }

    // -------------------------------------------------------------------------
    // 6. Multi-Window Manager
    // -------------------------------------------------------------------------

    [Fact]
    public void MacWindowManager_OpensMultipleWindowsSwitchesUiContextOnActivationAndClosesAllCleanly()
    {
        var fakeHost = new TestPlatformHost();
        MacWindowManager.BindHost(fakeHost);

        var opened = new List<MacManagedWindow>();
        var closed = new List<MacManagedWindow>();
        Action<MacManagedWindow> onOpened = w => opened.Add(w);
        Action<MacManagedWindow> onClosed = w => closed.Add(w);

        MacWindowManager.WindowOpened += onOpened;
        MacWindowManager.WindowClosed += onClosed;

        try
        {
            MacManagedWindow win1 = MacWindowManager.Open(
                new MacWindowOptions { Title = "Primary Editor", Width = 900, Height = 620 },
                _ => new MacLabel("Document 1"));

            MacManagedWindow win2 = MacWindowManager.OpenDialog(
                "Export Settings",
                _ => new MacLabel("Dialog Content"),
                width: 480,
                height: 320,
                owner: win1.Root);

            Assert.Equal(2, MacWindowManager.Windows.Count);
            Assert.Equal(2, opened.Count);
            Assert.Empty(closed);
            Assert.False(win1.IsModal);
            Assert.True(win2.IsModal);
            Assert.Same(win1.Root, win2.Owner);

            var platformWin1 = Assert.IsType<TestPlatformWindow>(win1.Window);
            var platformWin2 = Assert.IsType<TestPlatformWindow>(win2.Window);
            Assert.True(platformWin1.ShowCalled);
            Assert.True(platformWin2.ShowCalled);

            // Newly opened active window 2 is current MacUIContext
            Assert.Same(win2, MacWindowManager.ActiveWindow);
            Assert.Same(win2.Root, MacUIContext.Root);
            Assert.Same(win2.Window, MacUIContext.Window);
            Assert.Same(win2.FeedbackHost!.ToastManager, MacUIContext.ToastManager);

            // Activating Window 1 automatically switches MacUIContext to Window 1
            platformWin1.RaiseActivationChanged(true);
            Assert.Same(win1, MacWindowManager.ActiveWindow);
            Assert.Same(win1.Root, MacUIContext.Root);
            Assert.Same(win1.Window, MacUIContext.Window);
            Assert.Same(win1.FeedbackHost!.ToastManager, MacUIContext.ToastManager);

            // Activating Window 2 switches MacUIContext back to Window 2
            platformWin2.RaiseActivationChanged(true);
            Assert.Same(win2, MacWindowManager.ActiveWindow);
            Assert.Same(win2.Root, MacUIContext.Root);
            Assert.Same(win2.Window, MacUIContext.Window);
            Assert.Same(win2.FeedbackHost.ToastManager, MacUIContext.ToastManager);

            // CloseAll closes and cleans up all managed windows and clears MacUIContext
            MacWindowManager.CloseAll();
            Assert.Empty(MacWindowManager.Windows);
            Assert.Equal(2, closed.Count);
            Assert.True(win1.IsClosed);
            Assert.True(win2.IsClosed);
            Assert.True(platformWin1.IsDisposed);
            Assert.True(platformWin2.IsDisposed);
            Assert.Null(MacWindowManager.ActiveWindow);
            Assert.False(MacUIContext.IsRegistered);
        }
        finally
        {
            MacWindowManager.WindowOpened -= onOpened;
            MacWindowManager.WindowClosed -= onClosed;
        }
    }

    // -------------------------------------------------------------------------
    // 7. Native Child Control Host
    // -------------------------------------------------------------------------

    [Fact]
    public void MacNativeControlHost_AttachesSyncsHiDpiBoundsHidesDetachesAndRendersPlaceholderCard()
    {
        var mockNativeHost = new MockNativeChildHost();
        var window = new TestPlatformWindow
        {
            DpiScale = 1.5f,
            NativeChildHost = mockNativeHost
        };

        using var controlHost = new MacNativeControlHost(placeholderText: "WebView2 Surface")
        {
            Width = 200f,
            Height = 120f
        };

        var stack = new MacStackPanel(MacOrientation.Vertical, 0f)
        {
            Padding = new MacThickness(20f)
        };
        stack.AddChild(controlHost);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        root.AttachPlatformWindow(window);

        // 1. Detached state renders styled macOS placeholder card
        var detachedCanvas = new RecordingCanvas();
        root.RenderToCanvas(detachedCanvas, new MacSize(640f, 400f));

        Assert.False(controlHost.IsHandleAttached);
        Assert.Equal(0, mockNativeHost.UpdateCalls);
        Assert.Contains(detachedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "WebView2 Surface");
        Assert.Contains(detachedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "No native handle attached");
        Assert.Equal(0, detachedCanvas.SaveDepth);

        // 2. Attach fake native handle -> syncs HiDPI (1.5x) physical pixel bounds
        var fakeHwnd = new IntPtr(0x1A2B3C);
        Assert.True(controlHost.Attach(fakeHwnd));
        Assert.True(controlHost.IsHandleAttached);
        Assert.Single(mockNativeHost.AttachedHandles);
        Assert.Equal(fakeHwnd, mockNativeHost.AttachedHandles[0]);
        Assert.True(mockNativeHost.LastVisible);

        MacRect expectedPhysical = new(
            (float)Math.Round(controlHost.Bounds.X * 1.5f),
            (float)Math.Round(controlHost.Bounds.Y * 1.5f),
            (float)Math.Round(controlHost.Bounds.Width * 1.5f),
            (float)Math.Round(controlHost.Bounds.Height * 1.5f));
        Assert.Equal(expectedPhysical, controlHost.LastPhysicalBounds);
        Assert.Equal(expectedPhysical, mockNativeHost.LastBounds);
        Assert.Equal(300f, mockNativeHost.LastBounds.Width, precision: 2);
        Assert.Equal(180f, mockNativeHost.LastBounds.Height, precision: 2);

        // 3. Re-arrange & render while attached updates bounds and omits placeholder card text
        int updatesBeforeRender = mockNativeHost.UpdateCalls;
        controlHost.Width = 240f;
        var attachedCanvas = new RecordingCanvas();
        root.RenderToCanvas(attachedCanvas, new MacSize(640f, 400f));
        Assert.True(mockNativeHost.UpdateCalls > updatesBeforeRender);
        Assert.Equal(360f, mockNativeHost.LastBounds.Width, precision: 2);
        Assert.DoesNotContain(attachedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "No native handle attached");

        // 4. Hiding element hides native child window immediately
        controlHost.IsVisible = false;
        Assert.False(mockNativeHost.LastVisible);

        // 5. Detach releases the attached child handle cleanly; clearing ChildHandle keeps it detached across renders
        controlHost.IsVisible = true;
        controlHost.Detach();
        Assert.False(controlHost.IsHandleAttached);
        Assert.True(controlHost.LastPhysicalBounds.IsEmpty);
        Assert.Single(mockNativeHost.DetachedHandles);
        Assert.Equal(fakeHwnd, mockNativeHost.DetachedHandles[0]);

        controlHost.ChildHandle = IntPtr.Zero;
        var reDetachedCanvas = new RecordingCanvas();
        root.RenderToCanvas(reDetachedCanvas, new MacSize(640f, 400f));
        Assert.False(controlHost.IsHandleAttached);
        Assert.Contains(reDetachedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "WebView2 Surface");
        Assert.Contains(reDetachedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "No native handle attached");
    }

    // -------------------------------------------------------------------------
    // 8. Accessibility Tree & Win32 / Linux Bridges
    // -------------------------------------------------------------------------

    [Fact]
    public void AccessibilityTreeBuilder_AndWin32LinuxBridges_ExposeFullHierarchyHitTestAndFocus()
    {
        var saveBtn = new MacPushButton("Save Document");
        var checkBox = new MacCheckBox("Enable Auto-Save", isChecked: true);
        var toggle = new MacSwitch(true, "Sync Cloud");
        var textField = new MacTextField("Project Name") { Text = "MacUI Studio" };
        var slider = new MacSlider(0, 100, 75) { AccessibilityName = "Zoom Level" };

        var stack = new MacStackPanel(MacOrientation.Vertical, 10f)
        {
            Padding = new MacThickness(16f)
        }.AddRange(saveBtn, checkBox, toggle, textField, slider);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = stack };
        root.TitleBar.Title = "Accessibility Inspector";

        var window = new TestPlatformWindow();
        root.AttachPlatformWindow(window);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(680f, 520f));
        root.FocusManager.SetFocus(textField);

        Assert.NotNull(window.AccessibilityProvider);
        var builder = new MacAccessibilityTreeBuilder(root);
        MacAccessibilityNode tree = builder.BuildAccessibilityTree();

        Assert.Equal(MacAccessibilityRole.Window, tree.Role);
        Assert.Equal("Accessibility Inspector", tree.Name);

        var flat = new List<MacAccessibilityNode>();
        FlattenTree(tree, flat);

        MacAccessibilityNode? btnNode = flat.Find(n => n.Role == MacAccessibilityRole.Button && n.Name == "Save Document");
        MacAccessibilityNode? cbNode = flat.Find(n => n.Role == MacAccessibilityRole.CheckBox && n.Name == "Enable Auto-Save");
        MacAccessibilityNode? swNode = flat.Find(n => n.Role == MacAccessibilityRole.ToggleSwitch && n.Name == "Sync Cloud");
        MacAccessibilityNode? tfNode = flat.Find(n => n.Role == MacAccessibilityRole.TextBox && n.Name == "Project Name");
        MacAccessibilityNode? slNode = flat.Find(n => n.Role == MacAccessibilityRole.Slider && n.Name == "Zoom Level");

        Assert.NotNull(btnNode);
        Assert.NotNull(cbNode);
        Assert.Equal(true, cbNode!.IsChecked);
        Assert.NotNull(swNode);
        Assert.Equal(true, swNode!.IsChecked);
        Assert.NotNull(tfNode);
        Assert.Equal("MacUI Studio", tfNode!.Value);
        Assert.True(tfNode.IsFocused);
        Assert.NotNull(slNode);
        Assert.Equal("75", slNode!.Value);

        // Hit-testing returns the button node at its center
        MacAccessibilityNode? hit = builder.HitTestAccessibilityNode(saveBtn.Bounds.Center);
        Assert.NotNull(hit);
        Assert.Equal(MacAccessibilityRole.Button, hit!.Role);
        Assert.Equal("Save Document", hit.Name);

        // Focused node reports the focused text field
        MacAccessibilityNode? focused = builder.GetFocusedAccessibilityNode();
        Assert.NotNull(focused);
        Assert.Equal(MacAccessibilityRole.TextBox, focused!.Role);
        Assert.Equal("Project Name", focused.Name);
        Assert.True(focused.IsFocused);

        // Win32 UI Automation role mappings & fragment traversal
        Assert.Equal(Win32AccessibilityProvider.UiaWindowControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Window));
        Assert.Equal(Win32AccessibilityProvider.UiaButtonControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Button));
        Assert.Equal(Win32AccessibilityProvider.UiaCheckBoxControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.CheckBox));
        Assert.Equal(Win32AccessibilityProvider.UiaCheckBoxControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.ToggleSwitch));
        Assert.Equal(Win32AccessibilityProvider.UiaEditControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.TextBox));
        Assert.Equal(Win32AccessibilityProvider.UiaSliderControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Slider));
        Assert.Equal(Win32AccessibilityProvider.UiaHyperlinkControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Link));
        Assert.Equal(Win32AccessibilityProvider.UiaCustomControlTypeId, Win32AccessibilityProvider.MapAccessibilityRoleToUiaControlType(MacAccessibilityRole.Custom));

        var uiaRoot = new Win32AccessibilityProvider(IntPtr.Zero, builder, dpiScale: 1f);
        Assert.Equal("Accessibility Inspector", uiaRoot.GetPropertyValue(Win32AccessibilityProvider.UiaNamePropertyId));
        Assert.NotNull(uiaRoot.Navigate(UiaNavigateDirection.FirstChild));
        IRawElementProviderFragment? uiaFocus = uiaRoot.GetFocus();
        Assert.NotNull(uiaFocus);
        Assert.Equal("Project Name", ((IRawElementProviderSimple)uiaFocus!).GetPropertyValue(Win32AccessibilityProvider.UiaNamePropertyId));

        // Linux AT-SPI2 summary export
        string atSpiSummary = LinuxAccessibilityBridge.ExportAtSpiTreeSummary(builder);
        Assert.False(string.IsNullOrWhiteSpace(atSpiSummary));
        Assert.Contains("[frame] \"Accessibility Inspector\"", atSpiSummary);
        Assert.Contains("[push-button] \"Save Document\"", atSpiSummary);
        Assert.Contains("[check-box] \"Enable Auto-Save\"", atSpiSummary);
        Assert.Contains("[toggle-button] \"Sync Cloud\"", atSpiSummary);
        Assert.Contains("[text] \"Project Name\"", atSpiSummary);
        Assert.Contains("value=\"MacUI Studio\"", atSpiSummary);
        Assert.Contains("[slider] \"Zoom Level\"", atSpiSummary);
        Assert.Contains("focused", atSpiSummary);
        Assert.Contains("checked", atSpiSummary);
    }

    // -------------------------------------------------------------------------
    // 9. Full Multi-Layer Color Gradient SVG Document
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSvgDocumentAndMacSvgIcon_ParseAndRenderMultiLayerGradientsAndTransformsToSkia()
    {
        const string svgXml = """
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 128 128" width="128" height="128">
              <defs>
                <linearGradient id="tealBg" x1="0%" y1="0%" x2="100%" y2="100%">
                  <stop offset="0%" stop-color="#009E9E" />
                  <stop offset="100%" stop-color="#00D4C8" />
                </linearGradient>
                <radialGradient id="goldOrb" cx="50%" cy="50%" r="50%">
                  <stop offset="0%" stop-color="#FFE047" />
                  <stop offset="100%" stop-color="#E69500" />
                </radialGradient>
              </defs>
              <rect x="6" y="6" width="116" height="116" rx="22" fill="url(#tealBg)" />
              <g transform="translate(8, 6)">
                <path d="M22 92 L56 26 L90 92 Z" fill="url(#goldOrb)" stroke="#FFFFFF" stroke-width="2" />
                <circle cx="88" cy="30" r="14" fill="#FFD700" />
              </g>
            </svg>
            """;

        MacSvgDocument doc = MacSvgDocument.Parse(svgXml);
        Assert.Equal(new MacRect(0f, 0f, 128f, 128f), doc.ViewBox);
        Assert.Equal(2, doc.GradientCount);
        Assert.Equal(3, doc.ElementCount);

        MacSvgIcon icon = MacSvgIcon.FromSvgXml(svgXml, size: 128f);
        Assert.NotNull(icon.SvgDocument);
        icon.Measure(new MacSize(128f, 128f));
        icon.Arrange(new MacRect(0f, 0f, 128f, 128f));

        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(128, 128);
        using SkiaMacCanvas canvas = host.CreateCanvas();
        canvas.Clear(MacColor.Transparent);
        icon.Render(canvas);
        host.Flush();

        byte[] bgra = host.CopyPixelsBgra();
        int opaqueCount = 0;
        int tealPixels = 0;
        int goldPixels = 0;

        for (int i = 0; i < bgra.Length; i += 4)
        {
            byte b = bgra[i + 0];
            byte g = bgra[i + 1];
            byte r = bgra[i + 2];
            byte a = bgra[i + 3];

            if (a > 200)
            {
                opaqueCount++;
                if (g > 130 && b > 130 && r < 60)
                    tealPixels++;
                if (r > 190 && g > 125 && b < 90)
                    goldPixels++;
            }
        }

        Assert.True(opaqueCount > 8000, $"Expected substantial rendered SVG coverage, got {opaqueCount} opaque pixels.");
        Assert.True(tealPixels > 2500, $"Expected teal linearGradient background pixels, got {tealPixels}.");
        Assert.True(goldPixels > 1200, $"Expected gold radialGradient/circle pixels, got {goldPixels}.");
    }

    // -------------------------------------------------------------------------
    // 10. Animated GIF Decoding & Playback
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaAnimatedImageDecoder_AndMacImage_DecodeTwoFrameGifAndAdvanceAnimationTicks()
    {
        byte[] gifBytes = BuildMinimalTwoFrameGif();

        Assert.True(SkiaAnimatedImageDecoder.Shared.TryDecode(gifBytes, out MacAnimatedImageData? decoded));
        Assert.NotNull(decoded);
        Assert.Equal(2, decoded!.FrameCount);

        // Frame 0 had 0ms delay -> normalized to DefaultNormalizedDurationMs (100ms)
        Assert.Equal(SkiaAnimatedImageDecoder.DefaultNormalizedDurationMs, decoded.Frames[0].DurationMs);
        // Frame 1 had 80ms delay (8 centiseconds) -> preserved as 80ms
        Assert.Equal(80, decoded.Frames[1].DurationMs);
        Assert.Equal(2, decoded.Frames[0].Width);
        Assert.Equal(1, decoded.Frames[0].Height);

        // Verify frame 0 is solid Red (BGRA: 0, 0, 255, 255) and frame 1 is solid Blue (BGRA: 255, 0, 0, 255)
        byte[] f0 = decoded.Frames[0].BgraPixels;
        byte[] f1 = decoded.Frames[1].BgraPixels;
        Assert.Equal(0, f0[0]);
        Assert.Equal(0, f0[1]);
        Assert.Equal(255, f0[2]);
        Assert.Equal(255, f0[3]);

        Assert.Equal(255, f1[0]);
        Assert.Equal(0, f1[1]);
        Assert.Equal(0, f1[2]);
        Assert.Equal(255, f1[3]);

        IMacAnimatedImageDecoder? previousDecoder = MacImageSource.AnimatedDecoder;
        try
        {
            MacImageSource.AnimatedDecoder = SkiaAnimatedImageDecoder.Shared;
            MacImageSource source = MacImageSource.FromBytes(gifBytes, "two-frame.gif");
            var image = new MacImage(source);

            Assert.True(image.IsAnimated);
            Assert.Equal(2, image.FrameCount);
            Assert.True(image.HasActiveAnimation);
            Assert.Equal(0, image.CurrentFrameIndex);

            // Tick 50ms -> still on frame 0 (duration 100ms)
            image.OnAnimationTick(0.05);
            Assert.Equal(0, image.CurrentFrameIndex);

            // Tick another 60ms (total 110ms) -> advances to frame 1 (remainder 10ms)
            image.OnAnimationTick(0.06);
            Assert.Equal(1, image.CurrentFrameIndex);
            Assert.True(image.HasActiveAnimation);

            // Tick another 80ms (total 90ms on frame 1 >= 80ms) -> loops back to frame 0
            image.OnAnimationTick(0.08);
            Assert.Equal(0, image.CurrentFrameIndex);

            // Render onto Skia surface without error
            image.Measure(new MacSize(32f, 16f));
            image.Arrange(new MacRect(0f, 0f, 32f, 16f));
            using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(32, 16);
            using SkiaMacCanvas canvas = host.CreateCanvas();
            canvas.Clear(MacColor.Transparent);
            image.Render(canvas);
            host.Flush();

            image.PlayAnimation = false;
            Assert.False(image.HasActiveAnimation);
        }
        finally
        {
            MacImageSource.AnimatedDecoder = previousDecoder;
        }
    }

    // -------------------------------------------------------------------------
    // 11. HarfBuzz Complex Text Shaping
    // -------------------------------------------------------------------------

    [Fact]
    public void SkiaHarfBuzzTextShaper_DetectsAndShapesRtlEmojiZwjAndLigaturesAndRendersOnSkia()
    {
        SkiaHarfBuzzTextShaper shaper = SkiaHarfBuzzTextShaper.Shared;
        var style = new MacTextStyle(
            FontFamily: "SF Pro Text",
            FontSize: 15f,
            Weight: MacFontWeight.Regular,
            Color: MacColor.Black,
            Alignment: MacTextAlignment.Start,
            VerticalAlignment: MacVerticalAlignment.Center);

        const string arabic = "مرحبا";
        const string hebrew = "שלום";
        const string emojiZwj = "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466";
        const string ligatures = "-> => ===";

        Assert.False(shaper.RequiresComplexShaping("Hello World"));
        Assert.True(shaper.RequiresComplexShaping(arabic));
        Assert.True(shaper.RequiresComplexShaping(hebrew));
        Assert.True(shaper.RequiresComplexShaping(emojiZwj));
        Assert.True(shaper.RequiresComplexShaping(ligatures));

        MacTextShapingResult arabicResult = shaper.Shape(arabic, style);
        Assert.True(arabicResult.ContainsRtl);
        Assert.True(arabicResult.AdvanceWidth > 0f);
        Assert.True(arabicResult.GlyphCount > 0);

        MacTextShapingResult hebrewResult = shaper.Shape(hebrew, style);
        Assert.True(hebrewResult.ContainsRtl);
        Assert.True(hebrewResult.AdvanceWidth > 0f);
        Assert.True(hebrewResult.GlyphCount > 0);

        MacTextShapingResult emojiResult = shaper.Shape(emojiZwj, style);
        Assert.True(emojiResult.HasComplexEmoji);
        Assert.True(emojiResult.AdvanceWidth > 0f);
        Assert.True(emojiResult.GlyphCount > 0);

        MacTextShapingResult ligResult = shaper.Shape(ligatures, style with { FontFamily = "SF Mono" });
        Assert.True(ligResult.HasLigatures);
        Assert.True(ligResult.AdvanceWidth > 0f);
        Assert.True(ligResult.GlyphCount > 0);

        // Render all complex scripts onto SkiaMacCanvas without throwing and verify ink pixels
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(360, 120);
        using SkiaMacCanvas canvas = host.CreateCanvas();
        canvas.Clear(MacColor.White);
        canvas.DrawText(arabic, new MacRect(10f, 6f, 340f, 24f), style);
        canvas.DrawText(hebrew, new MacRect(10f, 32f, 340f, 24f), style);
        canvas.DrawText(emojiZwj, new MacRect(10f, 58f, 340f, 24f), style);
        canvas.DrawText(ligatures, new MacRect(10f, 84f, 340f, 24f), style with { FontFamily = "SF Mono" });
        host.Flush();

        byte[] bgra = host.CopyPixelsBgra();
        int inkPixels = 0;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            if (bgra[i] < 240 || bgra[i + 1] < 240 || bgra[i + 2] < 240)
                inkPixels++;
        }

        Assert.True(inkPixels > 50, $"Expected rendered ink pixels for shaped complex text, got {inkPixels}.");
    }

    // -------------------------------------------------------------------------
    // 12. IME Pre-Edit Composition Rendering
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTextField_ImePreEditCompositionRendersUnderlineCommandAndSkiaInk()
    {
        var field = new MacTextField("Input") { Width = 280f };
        var root = new MacWindowRoot(MacTheme.Light()) { Content = field };
        root.Measure(new MacSize(320f, 120f));
        root.Arrange(new MacRect(0f, 0f, 320f, 120f));
        root.FocusManager.SetFocus(field);

        var preEdit = new MacImeCompositionEventArgs("pinyin", cursorIndex: 3, isActive: true, isCommitted: false);
        field.OnImeComposition(preEdit);

        Assert.True(preEdit.Handled);
        Assert.True(field.IsImeComposing);
        Assert.Equal("pinyin", field.ImeCompositionText);
        Assert.Equal(string.Empty, field.Text);

        var rec = new RecordingCanvas();
        field.Render(rec);
        Assert.Equal(0, rec.SaveDepth);
        Assert.Contains(rec.Records, r => r.Command == "DrawText" && r.Detail == "pinyin");

        // Horizontal IME pre-edit underline (Width > 0, Height ~= 0) + vertical caret line
        Assert.Contains(rec.Records, r => r.Command == "DrawLine" && r.Bounds.Width > 5f && r.Bounds.Height <= 0.01f);
        Assert.True(rec.CountCommands("DrawLine") >= 2);

        // Rasterize onto SkiaSurfaceHost and confirm non-background ink pixels
        using SkiaSurfaceHost host = SkiaSurfaceHost.CreateSoftware(320, 120);
        using SkiaMacCanvas skiaCanvas = host.CreateCanvas();
        skiaCanvas.Clear(MacColor.White);
        field.Render(skiaCanvas);
        host.Flush();

        byte[] bgra = host.CopyPixelsBgra();
        int inkPixels = 0;
        for (int i = 0; i < bgra.Length; i += 4)
        {
            if (bgra[i] < 235 || bgra[i + 1] < 235 || bgra[i + 2] < 235)
                inkPixels++;
        }

        Assert.True(inkPixels > 40, $"Expected visible IME composition text/underline ink, got {inkPixels} pixels.");
    }

    // -------------------------------------------------------------------------
    // 13. Zero-Boilerplate MacBindableObject
    // -------------------------------------------------------------------------

    [Fact]
    public void MacBindableObject_SetPropertySubscribeAndControlBindingExtensionsWorkTwoWay()
    {
        var vm = new SampleViewModel
        {
            Title = "Initial Title",
            IsDarkEnabled = true
        };

        var raisedProps = new List<string>();
        vm.PropertyChanged += (_, e) => raisedProps.Add(e.PropertyName ?? string.Empty);

        // SetProperty returns false and skips PropertyChanged on identical value
        Assert.False(vm.TrySetTitle("Initial Title"));
        Assert.Empty(raisedProps);

        int titleSubHits = 0;
        using IDisposable titleSub = vm.Subscribe(nameof(SampleViewModel.Title), () => titleSubHits++);

        Assert.True(vm.TrySetTitle("Updated Title"));
        Assert.Single(raisedProps);
        Assert.Equal(nameof(SampleViewModel.Title), raisedProps[0]);
        Assert.Equal(1, titleSubHits);

        // Unrelated property change does not trigger Title subscriber
        vm.Counter = 7;
        Assert.Equal(1, vm.CounterCallbackHits);
        Assert.Equal(1, titleSubHits);

        // One-way MacLabel.BindText
        var label = new MacLabel();
        using IDisposable labelBinding = label.BindText(vm, nameof(SampleViewModel.Title), s => s.Title);
        Assert.Equal("Updated Title", label.Text);

        vm.Title = "Synced Label";
        Assert.Equal("Synced Label", label.Text);

        // Two-way MacTextField.BindText (loop-safe)
        var textField = new MacTextField();
        using IDisposable fieldBinding = textField.BindText(
            vm,
            nameof(SampleViewModel.Title),
            s => s.Title,
            (s, val) => s.Title = val);
        Assert.Equal("Synced Label", textField.Text);

        textField.Text = "Edited From Control";
        Assert.Equal("Edited From Control", vm.Title);
        Assert.Equal("Edited From Control", label.Text);

        // Two-way MacSwitch.BindIsOn
        var toggle = new MacSwitch();
        IDisposable switchBinding = toggle.BindIsOn(
            vm,
            nameof(SampleViewModel.IsDarkEnabled),
            s => s.IsDarkEnabled,
            (s, val) => s.IsDarkEnabled = val);
        Assert.True(toggle.IsOn);

        vm.IsDarkEnabled = false;
        Assert.False(toggle.IsOn);

        toggle.Toggle();
        Assert.True(vm.IsDarkEnabled);

        // Disposing stops further propagation
        switchBinding.Dispose();
        vm.IsDarkEnabled = false;
        Assert.True(toggle.IsOn);

        titleSub.Dispose();
        int beforeDisposeHits = titleSubHits;
        vm.Title = "After Unsubscribe";
        Assert.Equal(beforeDisposeHits, titleSubHits);
    }

    // -------------------------------------------------------------------------
    // 14. Wayland & Vulkan Probes + X11 _NET_WM_ICON Encoding
    // -------------------------------------------------------------------------

    [Fact]
    public void X11NetWmIcon_WaylandBackendOrder_AndWin32LinuxVulkanProbesOperateSafely()
    {
        // 1. X11Window.EncodeNetWmIconData
        Assert.Null(X11Window.EncodeNetWmIconData(null));

        // 2x1 premultiplied BGRA bitmap:
        // Pixel 0: opaque (R=0x12, G=0x34, B=0x56, A=0xFF) -> ARGB32 = 0xFF123456
        // Pixel 1: transparent (A=0x00) -> ARGB32 = 0x00000000
        byte[] bgra =
        {
            0x56, 0x34, 0x12, 0xFF,
            0x00, 0x00, 0x00, 0x00
        };
        MacImageSource iconSource = MacImageSource.FromBgraPixels(2, 1, bgra, "app-icon");
        uint[]? encodedIcon = X11Window.EncodeNetWmIconData(iconSource);

        Assert.NotNull(encodedIcon);
        Assert.Equal(4, encodedIcon!.Length); // [width, height, px0, px1]
        Assert.Equal(2u, encodedIcon[0]);
        Assert.Equal(1u, encodedIcon[1]);
        Assert.Equal(0xFF123456u, encodedIcon[2]);
        Assert.Equal(0x00000000u, encodedIcon[3]);

        // 2. WaylandWindow.GetDefaultBackendOrder
        IReadOnlyList<RenderBackendType> defaultOrder = WaylandWindow.GetDefaultBackendOrder(null);
        Assert.Equal(new[] { RenderBackendType.WaylandEgl, RenderBackendType.WaylandShm }, defaultOrder);

        IReadOnlyList<RenderBackendType> vulkanOrder = WaylandWindow.GetDefaultBackendOrder(
            new MacPlatformOptions { EnableVulkan = true });
        Assert.Equal(
            new[] { RenderBackendType.WaylandEgl, RenderBackendType.Vulkan, RenderBackendType.WaylandShm },
            vulkanOrder);

        IReadOnlyList<RenderBackendType> customShmOrder = WaylandWindow.GetDefaultBackendOrder(
            new MacPlatformOptions
            {
                EnableVulkan = true,
                PreferredBackends = new[] { RenderBackendType.WaylandShm }
            });
        Assert.Equal(new[] { RenderBackendType.Vulkan, RenderBackendType.WaylandShm }, customShmOrder);

        // 3. Win32VulkanProbe.ProbeDetailed (safe on any machine with or without Vulkan GPU)
        Win32VulkanProbeResult win32Probe = Win32VulkanProbe.ProbeDetailed();
        Assert.NotNull(win32Probe);
        Assert.False(string.IsNullOrWhiteSpace(win32Probe.Description));
        Assert.NotNull(win32Probe.ApiVersion);
        Assert.NotNull(win32Probe.PhysicalDeviceNames);
        Assert.Equal(win32Probe.PhysicalDeviceNames.Count, win32Probe.PhysicalDeviceCount);

        // 4. X11VulkanProbe.ProbeDetailed & FormatSurfaceSummary
        LinuxVulkanDiagnostics linuxProbe = X11VulkanProbe.ProbeDetailed();
        Assert.NotNull(linuxProbe);
        Assert.False(string.IsNullOrWhiteSpace(linuxProbe.Description));
        if (!PlatformInfo.IsLinux)
        {
            Assert.False(linuxProbe.LoaderAvailable);
            Assert.False(linuxProbe.HasXlibSurfaceEntryPoint);
            Assert.False(linuxProbe.HasWaylandSurfaceEntryPoint);
        }

        Assert.Equal(
            "vkCreateXlibSurfaceKHR=available, vkCreateWaylandSurfaceKHR=missing",
            X11VulkanProbe.FormatSurfaceSummary(hasXlibSurface: true, hasWaylandSurface: false));
    }

    // -------------------------------------------------------------------------
    // 15. Win32 IME Re-entrancy Regression (StackOverflowException Prevention)
    // -------------------------------------------------------------------------

    [Fact]
    public void Win32ImeHelper_ShouldUpdateImePositionOnNotify_RejectsSelfTriggeredCommands()
    {
        // Self-triggered notifications sent synchronously by ImmSetCompositionWindow / ImmSetCandidateWindow
        // MUST be ignored so WndProc never infinitely recurses into ApplyWin32ImePosition().
        Assert.False(Win32ImeHelper.ShouldUpdateImePositionOnNotify(Win32Native.IMN_SETCOMPOSITIONWINDOW));
        Assert.False(Win32ImeHelper.ShouldUpdateImePositionOnNotify(Win32Native.IMN_SETCANDIDATEPOS));
        Assert.False(Win32ImeHelper.ShouldUpdateImePositionOnNotify(Win32Native.IMN_SETCOMPOSITIONFONT));
        Assert.False(Win32ImeHelper.ShouldUpdateImePositionOnNotify(Win32Native.IMN_SETOPENSTATUS));
        Assert.False(Win32ImeHelper.ShouldUpdateImePositionOnNotify(Win32Native.IMN_SETCONVERSIONMODE));
        Assert.False(Win32ImeHelper.ShouldUpdateImePositionOnNotify(Win32Native.IMN_CLOSECANDIDATE));

        // Only candidate-window open/change notifications should trigger repositioning.
        Assert.True(Win32ImeHelper.ShouldUpdateImePositionOnNotify(Win32Native.IMN_OPENCANDIDATE));
        Assert.True(Win32ImeHelper.ShouldUpdateImePositionOnNotify(Win32Native.IMN_CHANGECANDIDATE));
    }

    [Fact]
    public void Win32Window_SetImeCaretRect_DoesNotStackOverflowOnLiveNativeWindow()
    {
        if (!PlatformInfo.IsWindows)
            return;

        using var host = new Win32PlatformHost();
        using IPlatformWindow window = host.CreateWindow(
            new MacWindowOptions
            {
                Title = "IME Regression Test",
                Width = 320,
                Height = 200,
                StartCentered = false
            },
            new MacPlatformOptions
            {
                PreferredBackends = new[] { RenderBackendType.Software },
                EnablePerMonitorDpi = true
            });

        Assert.NotEqual(IntPtr.Zero, window.NativeHandle);

        // Show the native window first (matching real interactive usage where imm32 attaches the default IME context).
        window.Show();

        // Exercise repeated caret updates (exact repro that previously caused StackOverflowException via
        // ImmSetCompositionWindow -> WM_IME_NOTIFY(IMN_SETCOMPOSITIONWINDOW) -> ApplyWin32ImePosition).
        for (int i = 0; i < 20; i++)
        {
            window.SetImeCaretRect(new MacRect(24f + i * 4f, 48f, 2f, 20f));
        }

        // Also send synchronous WM_IME_STARTCOMPOSITION and WM_IME_NOTIFY messages directly to WndProc
        // to verify the command filter and re-entrancy guard under live IMM32 activity.
        Win32Native.SendMessageW(
            window.NativeHandle,
            Win32Native.WM_IME_STARTCOMPOSITION,
            IntPtr.Zero,
            IntPtr.Zero);
        Win32Native.SendMessageW(
            window.NativeHandle,
            Win32Native.WM_IME_NOTIFY,
            new IntPtr(Win32Native.IMN_SETCOMPOSITIONWINDOW),
            IntPtr.Zero);
        Win32Native.SendMessageW(
            window.NativeHandle,
            Win32Native.WM_IME_NOTIFY,
            new IntPtr(Win32Native.IMN_SETCANDIDATEPOS),
            IntPtr.Zero);
        Win32Native.SendMessageW(
            window.NativeHandle,
            Win32Native.WM_IME_NOTIFY,
            new IntPtr(Win32Native.IMN_OPENCANDIDATE),
            IntPtr.Zero);
        Win32Native.SendMessageW(
            window.NativeHandle,
            Win32Native.WM_IME_NOTIFY,
            new IntPtr(Win32Native.IMN_CHANGECANDIDATE),
            IntPtr.Zero);
        Win32Native.SendMessageW(
            window.NativeHandle,
            Win32Native.WM_IME_ENDCOMPOSITION,
            IntPtr.Zero,
            IntPtr.Zero);
    }

    [Fact]
    public void MacWindowRoot_ImeCommittedText_FallsBackToTextInputWhenControlDoesNotOverrideOnImeComposition()
    {
        var textField = new MacTextField { Width = 220f, Height = 30f };
        var codeEditor = new MacCodeEditor { Width = 320f, Height = 120f };
        var panel = new MacStackPanel(MacOrientation.Vertical, 8f);
        panel.AddChild(textField);
        panel.AddChild(codeEditor);

        var root = new MacWindowRoot(MacTheme.Light()) { Content = panel };
        var window = new TestPlatformWindow();
        root.AttachPlatformWindow(window);
        root.RenderToCanvas(new RecordingCanvas(), new MacSize(640f, 400f));

        // 1. Control overriding OnImeComposition (MacTextField): handles commit once without duplicate TextInput.
        root.FocusManager.SetFocus(textField);
        window.SimulateImeCommitWithFallback("你好");
        Assert.Equal("你好", textField.Text);

        // 2. Control only overriding OnTextInput (MacCodeEditor): receives committed IME text via fallback TextInput.
        root.FocusManager.SetFocus(codeEditor);
        window.SimulateImeCommitWithFallback("世界");
        Assert.Contains("世界", codeEditor.Text);
    }

    // -------------------------------------------------------------------------
    // Helpers & Mocks
    // -------------------------------------------------------------------------

    private static void FlattenTree(MacAccessibilityNode node, List<MacAccessibilityNode> output)
    {
        output.Add(node);
        for (int i = 0; i < node.Children.Count; i++)
            FlattenTree(node.Children[i], output);
    }

    /// <summary>
    /// Builds a valid minimal 2x1 2-frame looping GIF89a image in memory:
    /// Frame 0: solid red (#FF0000), 0ms delay (normalized to 100ms).
    /// Frame 1: solid blue (#0000FF), 80ms delay (8 centiseconds).
    /// </summary>
    private static byte[] BuildMinimalTwoFrameGif()
    {
        return new byte[]
        {
            // Header: "GIF89a"
            0x47, 0x49, 0x46, 0x38, 0x39, 0x61,
            // Logical Screen Descriptor: 2x1, GCT flag=1 (2 entries), bg=0, aspect=0
            0x02, 0x00, 0x01, 0x00, 0x80, 0x00, 0x00,
            // Global Color Table: Entry 0 = Red (255,0,0), Entry 1 = Blue (0,0,255)
            0xFF, 0x00, 0x00,
            0x00, 0x00, 0xFF,
            // NETSCAPE2.0 Application Extension (infinite loop count = 0)
            0x21, 0xFF, 0x0B,
            0x4E, 0x45, 0x54, 0x53, 0x43, 0x41, 0x50, 0x45, 0x32, 0x2E, 0x30,
            0x03, 0x01, 0x00, 0x00, 0x00,
            // Frame 0 Graphic Control Extension: disposal=keep (0x04), delay=0cs (0ms), no transparency
            0x21, 0xF9, 0x04, 0x04, 0x00, 0x00, 0x00, 0x00,
            // Frame 0 Image Descriptor: (0,0,2,1), no local CT
            0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01, 0x00, 0x00,
            // Frame 0 LZW Data (minCodeSize=2): codes [Clear=4, 0, 0, EOI=5] -> 0x04, 0x0A
            0x02, 0x02, 0x04, 0x0A, 0x00,
            // Frame 1 Graphic Control Extension: disposal=keep (0x04), delay=8cs (80ms), no transparency
            0x21, 0xF9, 0x04, 0x04, 0x08, 0x00, 0x00, 0x00,
            // Frame 1 Image Descriptor: (0,0,2,1), no local CT
            0x2C, 0x00, 0x00, 0x00, 0x00, 0x02, 0x00, 0x01, 0x00, 0x00,
            // Frame 1 LZW Data (minCodeSize=2): codes [Clear=4, 1, 1, EOI=5] -> 0x4C, 0x0A
            0x02, 0x02, 0x4C, 0x0A, 0x00,
            // GIF Trailer
            0x3B
        };
    }

    private sealed class SampleViewModel : MacBindableObject
    {
        private string _title = string.Empty;
        private bool _isDarkEnabled;
        private int _counter;

        public int CounterCallbackHits { get; private set; }

        public string Title
        {
            get => _title;
            set => SetProperty(ref _title, value);
        }

        public bool IsDarkEnabled
        {
            get => _isDarkEnabled;
            set => SetProperty(ref _isDarkEnabled, value);
        }

        public int Counter
        {
            get => _counter;
            set => SetProperty(ref _counter, value, () => CounterCallbackHits++);
        }

        public bool TrySetTitle(string value) => SetProperty(ref _title, value, nameof(Title));
    }

    private sealed class MockFileDialogProvider : IMacFileDialogProvider
    {
        public MacOpenFileOptions? LastOpenOptions { get; private set; }
        public MacSaveFileOptions? LastSaveOptions { get; private set; }
        public MacFolderPickerOptions? LastFolderOptions { get; private set; }

        public MacFileDialogResult NextOpenResult { get; set; } = MacFileDialogResult.Cancelled;
        public MacFileDialogResult NextSaveResult { get; set; } = MacFileDialogResult.Cancelled;
        public MacFileDialogResult NextFolderResult { get; set; } = MacFileDialogResult.Cancelled;

        public MacFileDialogResult ShowOpenFileDialog(MacOpenFileOptions options)
        {
            LastOpenOptions = options;
            return NextOpenResult;
        }

        public MacFileDialogResult ShowSaveFileDialog(MacSaveFileOptions options)
        {
            LastSaveOptions = options;
            return NextSaveResult;
        }

        public MacFileDialogResult ShowFolderPickerDialog(MacFolderPickerOptions options)
        {
            LastFolderOptions = options;
            return NextFolderResult;
        }
    }

    private sealed class MockNativeChildHost : IMacNativeChildHost
    {
        public List<IntPtr> AttachedHandles { get; } = new();
        public List<IntPtr> DetachedHandles { get; } = new();
        public int UpdateCalls { get; private set; }
        public IntPtr LastUpdatedHandle { get; private set; }
        public MacRect LastBounds { get; private set; } = MacRect.Empty;
        public bool LastVisible { get; private set; }

        public bool AttachChildHandle(IntPtr childHandle)
        {
            if (childHandle == IntPtr.Zero)
                return false;

            AttachedHandles.Add(childHandle);
            return true;
        }

        public void UpdateChildBounds(IntPtr childHandle, MacRect physicalPixelBounds, bool visible)
        {
            UpdateCalls++;
            LastUpdatedHandle = childHandle;
            LastBounds = physicalPixelBounds;
            LastVisible = visible;
        }

        public void DetachChildHandle(IntPtr childHandle)
        {
            DetachedHandles.Add(childHandle);
        }
    }

    private sealed class TestPlatformHost : IPlatformHost
    {
        public string PlatformName => "TestHost";
        public List<TestPlatformWindow> CreatedWindows { get; } = new();

        public IPlatformWindow CreateWindow(MacWindowOptions windowOptions, MacPlatformOptions? platformOptions = null)
        {
            var win = new TestPlatformWindow
            {
                Title = windowOptions.Title,
                ClientSize = new MacSize(windowOptions.Width, windowOptions.Height),
                MinimizeEffect = windowOptions.TransitionOptions.MinimizeEffect,
                MinimizeEffectDurationMs = windowOptions.TransitionOptions.DurationMs
            };
            CreatedWindows.Add(win);
            return win;
        }

        public void Run(IPlatformWindow mainWindow) { }
        public void RequestExit() { }
        public void PostToUiThread(Action action) => action();
        public void Dispose() { }
    }

    private sealed class TestPlatformWindow : IPlatformWindow
    {
        public IntPtr FakeNativeHandle { get; set; } = IntPtr.Zero;
        public IntPtr NativeHandle => FakeNativeHandle;
        public MacSize ClientSize { get; set; } = new(640f, 400f);
        public float DpiScale { get; set; } = 1f;
        public MacWindowState WindowState => MacWindowState.Normal;
        public bool IsActive { get; private set; } = true;
        public bool SupportsPerPixelTransparency { get; set; } = true;
        public string Title { get; set; } = string.Empty;
        public RenderBackendType ActiveBackendOverride { get; set; } = RenderBackendType.Software;
        public RenderBackendType ActiveBackend => ActiveBackendOverride;
        public string RendererDescription => "TestSoftware";
        public BackendSelectionResult BackendDiagnostics { get; } =
            new(RenderBackendType.Software, "TestSoftware", Array.Empty<BackendAttemptRecord>());
        public IMacClipboard Clipboard { get; } = new InMemoryClipboard();
        public Func<MacPoint, MacHitTestResult>? HitTestCallback { get; set; }
        public Func<bool>? HasPendingRenderCallback { get; set; }
        public MacWindowMinimizeEffect MinimizeEffect { get; set; }
        public int MinimizeEffectDurationMs { get; set; } = 360;
        public MacWindowMaximizeEffect MaximizeEffect { get; set; } = MacWindowMaximizeEffect.SmoothMorph;
        public int MaximizeEffectDurationMs { get; set; } = 280;
        public IMacNativeChildHost? NativeChildHost { get; set; }
        public IMacAccessibilityProvider? AccessibilityProvider { get; set; }

        public bool ShowCalled { get; private set; }
        public bool IsDisposed { get; private set; }
        public MacImageSource? LastWindowIcon { get; private set; }
        public MacWindowBackdropType LastBackdrop { get; private set; }
        public MacTaskbarProgressState LastTaskbarState { get; private set; }
        public double LastTaskbarProgress { get; private set; }

        public void Show() => ShowCalled = true;

        public void Close()
        {
            var args = new MacWindowClosingEventArgs(MacWindowCloseReason.User);
            Closing?.Invoke(args);
            if (!args.Cancel)
                Closed?.Invoke();
        }

        public void Minimize() { }
        public void ToggleMaximize() { }
        public void BeginWindowDrag() { }
        public void SetCursor(MacCursorType cursor) { }
        public void Invalidate() { }
        public void PlayMinimizeEffectPreview() { }
        public void PlayMaximizeEffectPreview() { }
        public void SetImeCaretRect(MacRect dipRect) { }
        public void SetWindowIcon(MacImageSource? icon) => LastWindowIcon = icon;
        public void SetBackdrop(MacWindowBackdropType backdrop) => LastBackdrop = backdrop;

        public void SetTaskbarProgress(MacTaskbarProgressState state, double progress = 0.0)
        {
            LastTaskbarState = state;
            LastTaskbarProgress = progress;
        }

        public void RaiseKeyDown(MacKeyEventArgs e) => KeyDown?.Invoke(e);
        public void RaiseFilesDropped(MacFileDropEventArgs e) => FilesDropped?.Invoke(e);
        public void RaiseSystemThemeChanged(MacThemeMode mode) => SystemThemeChanged?.Invoke(mode);

        public void SimulateImeCommitWithFallback(string committedText)
        {
            var args = new MacImeCompositionEventArgs(committedText, committedText.Length, isActive: false, isCommitted: true);
            ImeComposition?.Invoke(args);
            if (!args.Handled)
                TextInput?.Invoke(new MacTextInputEventArgs(committedText));
        }

        public void RaiseActivationChanged(bool isActive)
        {
            IsActive = isActive;
            ActivationChanged?.Invoke(isActive);
        }

        public void Dispose()
        {
            IsDisposed = true;
        }

        public event Action<IMacCanvas, MacSize, float>? RenderFrame { add { } remove { } }
        public event Action<MacSize>? Resized { add { } remove { } }
        public event Action<float>? DpiChanged { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerMoved { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerPressed { add { } remove { } }
        public event Action<MacPointerEventArgs>? PointerReleased { add { } remove { } }
        public event Action? PointerExited { add { } remove { } }
        public event Action<MacScrollEventArgs>? ScrollWheel { add { } remove { } }
        public event Action<MacKeyEventArgs>? KeyDown;
        public event Action<MacKeyEventArgs>? KeyUp { add { } remove { } }
        public event Action<MacTextInputEventArgs>? TextInput;
        public event Action<MacImeCompositionEventArgs>? ImeComposition;
        public event Action<bool>? ActivationChanged;
        public event Action<MacWindowClosingEventArgs>? Closing;
        public event Action<MacFileDropEventArgs>? FilesDropped;
        public event Action<MacThemeMode>? SystemThemeChanged;
        public event Action? Closed;
    }
}
