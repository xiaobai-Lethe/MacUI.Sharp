using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Layout;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Controls;

public sealed class NewControlsBatch1Tests
{
    private static MacWindowRoot HostInWindow(
        MacElement content,
        float width = 820f,
        float height = 520f,
        MacTheme? theme = null)
    {
        var root = new MacWindowRoot(theme ?? MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Content = content
        };
        root.Measure(new MacSize(width, height));
        root.Arrange(new MacRect(0f, 0f, width, height));
        return root;
    }

    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width,
        float height,
        MacTheme theme)
    {
        element.LocalTheme = theme;
        element.Measure(new MacSize(width, height));
        element.Arrange(new MacRect(0f, 0f, width, height));

        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    private static RecordingCanvas RenderRootBalanced(MacWindowRoot root)
    {
        var canvas = new RecordingCanvas();
        root.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    // -------------------------------------------------------------------------
    // 1. MacCascader
    // -------------------------------------------------------------------------

    [Fact]
    public void MacCascader_SupportsMultiLevelSelectionPopupSearchKeyboardAndDualThemes()
    {
        string prevLang = MacLocalization.Current.CurrentLanguage;
        try
        {
            var pudong = new MacCascaderNode("pudong", "Pudong", MacIconGlyph.Sparkles);
            var jingan = new MacCascaderNode("jingan", "Jing'an");
            var shanghai = new MacCascaderNode("sh", "Shanghai", MacIconGlyph.Layers)
                .AddChild(pudong)
                .AddChild(jingan);

            var haidian = new MacCascaderNode("haidian", "Haidian");
            var beijing = new MacCascaderNode("bj", "Beijing")
                .AddChild(haidian);

            var china = new MacCascaderNode("cn", "China", MacIconGlyph.Overview)
                .AddChild(shanghai)
                .AddChild(beijing);

            var cupertino = new MacCascaderNode("cupertino", "Cupertino");
            var california = new MacCascaderNode("ca", "California")
                .AddChild(cupertino);
            var usa = new MacCascaderNode("us", "United States")
                .AddChild(california);

            var disabledRegion = new MacCascaderNode("disabled", "Restricted", isEnabled: false);

            var cascader = new MacCascader
            {
                AllowClear = true,
                Separator = " / "
            }
            .AddOption(china)
            .AddOption(usa)
            .AddOption(disabledRegion);

            // Localization defaults
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            Assert.Equal("请选择...", cascader.Placeholder);
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            Assert.Equal("Select...", cascader.Placeholder);

            var selections = new List<IReadOnlyList<MacCascaderNode>>();
            int openedCount = 0;
            int closedCount = 0;
            cascader.SelectionChanged += path => selections.Add(path);
            cascader.PopupOpened += () => openedCount++;
            cascader.PopupClosed += () => closedCount++;

            // Unattached fallback open/close works safely without throwing
            cascader.OpenPopup();
            Assert.True(cascader.IsOpen);
            Assert.Equal(1, openedCount);
            cascader.ClosePopup();
            Assert.False(cascader.IsOpen);
            Assert.Equal(1, closedCount);

            // Host inside MacWindowRoot with PopupLayer
            MacWindowRoot root = HostInWindow(cascader, 760f, 440f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            cascader.Arrange(new MacRect(24f, 60f, 260f, 30f));

            // Space opens popup inside MacPopupLayer
            cascader.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
            Assert.True(cascader.IsOpen);
            Assert.True(root.PopupLayer.HasOpenPopups);

            RecordingCanvas openGlassCanvas = RenderRootBalanced(root);
            Assert.True(openGlassCanvas.HasCommand("DrawBackdropBlur"));
            Assert.Contains(openGlassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "China");
            Assert.Contains(openGlassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Shanghai");

            // Keyboard drill-down: Right (into Shanghai) -> Right (into Pudong) -> Enter commits & closes
            cascader.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
            cascader.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
            cascader.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));

            Assert.False(cascader.IsOpen);
            Assert.False(root.PopupLayer.HasOpenPopups);
            Assert.Equal(new[] { "cn", "sh", "pudong" }, cascader.SelectedValuePath);
            Assert.Equal("China / Shanghai / Pudong", cascader.DisplayText);
            Assert.Single(selections);

            // Searchable mode filters flattened paths and renders cleanly
            cascader.IsSearchable = true;
            cascader.OpenPopup();
            cascader.SearchText = "Cupertino";
            RecordingCanvas searchCanvas = RenderRootBalanced(root);
            Assert.Contains(searchCanvas.Records, r => r.Command == "DrawText" && r.Detail == "United States / California / Cupertino");

            // Enter selects the filtered search match
            cascader.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
            Assert.False(cascader.IsOpen);
            Assert.Equal(new[] { "us", "ca", "cupertino" }, cascader.SelectedValuePath);

            // Backspace clears selection when AllowClear is enabled
            cascader.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace));
            Assert.Empty(cascader.SelectedPath);
            Assert.Equal(string.Empty, cascader.DisplayText);

            // ChangeOnSelect allows selecting intermediate parent node via keyboard
            cascader.ChangeOnSelect = true;
            cascader.IsSearchable = false;
            cascader.OpenPopup();
            cascader.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
            Assert.Single(cascader.SelectedPath);
            Assert.Equal("cn", cascader.SelectedValuePath[0]);
            cascader.ClosePopup();

            // Standalone Classic Light & Liquid Glass Dark renders are balanced
            cascader.SelectByValues(new[] { "cn", "bj", "haidian" });
            RecordingCanvas classicLight = LayoutAndRender(cascader, 260f, 32f, MacTheme.Light(MacVisualStyle.Classic));
            Assert.Contains(classicLight.Records, r => r.Command == "DrawText" && r.Detail == "China / Beijing / Haidian");

            RecordingCanvas glassDark = LayoutAndRender(cascader, 260f, 32f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.True(glassDark.HasCommand("DrawBackdropBlur"));
        }
        finally
        {
            MacLocalization.Current.CurrentLanguage = prevLang;
        }
    }

    // -------------------------------------------------------------------------
    // 2. MacColumnView (Finder Miller Columns)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacColumnView_NavigatesHierarchyWithPointerAndKeyboardAndRendersPreviewInspector()
    {
        var programCs = new MacColumnItem("prog", "Program.cs", "C# Source — 4.2 KB", MacIconGlyph.Layers, isFolder: false, accentTag: MacSystemColors.SystemBlue.Light)
            .WithMetadata("Kind", "C# Source File")
            .WithMetadata("Size", "4,280 bytes")
            .WithMetadata("Modified", "Today 10:24");

        var readmeMd = new MacColumnItem("readme", "README.md", "Markdown Document", MacIconGlyph.Info, isFolder: false)
            .WithMetadata("Kind", "Markdown");

        var srcFolder = new MacColumnItem("src", "src", isFolder: true)
            .AddChild(programCs)
            .AddChild(readmeMd);

        var docsFolder = new MacColumnItem("docs", "docs", isFolder: true)
            .AddChild(new MacColumnItem("hig", "HIG.pdf", "PDF Document"));

        var workspace = new MacColumnItem("ws", "MacUI.Sharp", isFolder: true)
            .AddChild(srcFolder)
            .AddChild(docsFolder);

        var columnView = new MacColumnView
        {
            ColumnWidth = 180f,
            ShowPreviewColumn = true
        }
        .AddRootItem(workspace)
        .AddRootItem(new MacColumnItem("notes", "ReleaseNotes.txt", "Plain Text"));

        var pathChanges = new List<int>();
        MacColumnItem? activatedLeaf = null;
        columnView.SelectionChanged += p => pathChanges.Add(p.Count);
        columnView.ItemActivated += item => activatedLeaf = item;

        // Initial layout and Classic Light render
        RecordingCanvas initialCanvas = LayoutAndRender(columnView, 760f, 340f, MacTheme.Light(MacVisualStyle.Classic));
        Assert.Equal(1, columnView.VisibleColumnCount);
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "MacUI.Sharp");

        // Pointer click on first root folder ("MacUI.Sharp") opens column 2 ("src", "docs")
        columnView.OnPointerPressed(new MacPointerEventArgs(new MacPoint(50f, 18f), MacPointerButton.Left));
        Assert.Equal(2, columnView.VisibleColumnCount);
        Assert.Same(workspace, columnView.SelectedItem);
        Assert.Equal(0, columnView.ActiveColumnIndex);

        // Keyboard Right enters "src" (column 1 -> opens column 2 with Program.cs & README.md)
        columnView.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(1, columnView.ActiveColumnIndex);
        Assert.Same(srcFolder, columnView.SelectedItem);
        Assert.Equal(3, columnView.VisibleColumnCount);

        // Keyboard Right enters "Program.cs" (leaf in column 2), triggering Finder Preview Inspector
        columnView.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(2, columnView.ActiveColumnIndex);
        Assert.Same(programCs, columnView.SelectedItem);
        Assert.Equal(3, columnView.SelectedPath.Count);

        // Liquid Glass Dark render includes preview inspector title, subtitle, and metadata
        RecordingCanvas previewCanvas = LayoutAndRender(columnView, 820f, 360f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(previewCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(previewCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Program.cs");
        Assert.Contains(previewCanvas.Records, r => r.Command == "DrawText" && r.Detail == "C# Source — 4.2 KB");
        Assert.Contains(previewCanvas.Records, r => r.Command == "DrawText" && r.Detail == "4,280 bytes");

        // Enter on leaf raises ItemActivated
        columnView.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Same(programCs, activatedLeaf);

        // Down selects sibling README.md, Up returns to Program.cs
        columnView.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.Same(readmeMd, columnView.SelectedItem);
        columnView.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.Same(programCs, columnView.SelectedItem);

        // Left returns to parent folder ("src")
        columnView.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1, columnView.ActiveColumnIndex);
        Assert.Same(srcFolder, columnView.SelectedItem);

        // Narrow viewport enables horizontal scrolling
        columnView.Measure(new MacSize(300f, 300f));
        columnView.Arrange(new MacRect(0f, 0f, 300f, 300f));
        Assert.True(columnView.MaxHorizontalScrollOffset > 0f);
        columnView.HorizontalScrollOffset = 50f;
        Assert.Equal(50f, columnView.HorizontalScrollOffset, precision: 2);
        Assert.True(pathChanges.Count >= 5);
    }

    // -------------------------------------------------------------------------
    // 3. MacSplitView (2/3-Pane Collapsible Workspace)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacSplitView_HandlesThreePaneDragResizeAnimatedCollapseAndVerticalTwoPane()
    {
        var leading = new MacLabel("Sidebar");
        var middle = new MacLabel("Content List");
        var trailing = new MacLabel("Detail Editor");

        var split = new MacSplitView(MacOrientation.Horizontal)
        {
            LeadingPane = leading,
            MiddlePane = middle,
            TrailingPane = trailing,
            LeadingWidth = 200f,
            MinLeadingWidth = 140f,
            MaxLeadingWidth = 360f,
            MiddleWidth = 240f,
            MinMiddleWidth = 160f,
            MaxMiddleWidth = 400f,
            MinTrailingWidth = 200f,
            AnimateCollapse = true
        };

        var sizeEvents = new List<(float L, float M, float T)>();
        var collapseEvents = new List<(bool L, bool M)>();
        split.PaneSizesChanged += (l, m, t) => sizeEvents.Add((l, m, t));
        split.CollapsedStateChanged += (l, m) => collapseEvents.Add((l, m));

        RecordingCanvas lightCanvas = LayoutAndRender(split, 1000f, 600f, MacTheme.Light(MacVisualStyle.Classic));
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Sidebar");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Content List");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Detail Editor");
        Assert.Equal(200f, split.CurrentLeadingSize, precision: 1);
        Assert.Equal(240f, split.CurrentMiddleSize, precision: 1);
        Assert.Equal(558f, split.CurrentTrailingSize, precision: 1);

        // Hit-test divider 0 (at x = 200.5) sets ResizeHorizontal cursor & dragging resizes LeadingWidth
        Assert.Equal(0, split.HitTestDivider(new MacPoint(200.5f, 250f)));
        var pressDiv0 = new MacPointerEventArgs(new MacPoint(200.5f, 250f), MacPointerButton.Left);
        split.OnPointerPressed(pressDiv0);
        Assert.True(pressDiv0.Handled);
        Assert.Equal(MacCursorType.ResizeHorizontal, split.Cursor);

        split.OnPointerMoved(new MacPointerEventArgs(new MacPoint(260.5f, 250f), MacPointerButton.Left));
        split.OnPointerReleased(new MacPointerEventArgs(new MacPoint(260.5f, 250f), MacPointerButton.Left));
        Assert.Equal(260f, split.LeadingWidth, precision: 1);
        Assert.Equal(260f, split.CurrentLeadingSize, precision: 1);

        // Hit-test divider 1 (at x = 260 + 1 + 240 + 0.5 = 501.5) & drag resizes MiddleWidth
        Assert.Equal(1, split.HitTestDivider(new MacPoint(501.5f, 250f)));
        split.OnPointerPressed(new MacPointerEventArgs(new MacPoint(501.5f, 250f), MacPointerButton.Left));
        split.OnPointerMoved(new MacPointerEventArgs(new MacPoint(541.5f, 250f), MacPointerButton.Left));
        split.OnPointerReleased(new MacPointerEventArgs(new MacPoint(541.5f, 250f), MacPointerButton.Left));
        Assert.Equal(280f, split.MiddleWidth, precision: 1);

        // Smooth animated collapse of LeadingPane via ToggleLeading() + OnAnimationTick
        Assert.True(split.ToggleLeading());
        Assert.True(split.IsLeadingCollapsed);
        Assert.True(split.IsAnimating);
        Assert.Single(collapseEvents);

        for (int i = 0; i < 60; i++)
            split.OnAnimationTick(0.05);

        Assert.False(split.IsAnimating);
        Assert.Equal(0f, split.CurrentLeadingSize, precision: 1);

        // ToggleMiddle collapses middle pane too, leaving trailing full width
        Assert.True(split.ToggleMiddle());
        for (int i = 0; i < 60; i++)
            split.OnAnimationTick(0.05);
        Assert.Equal(0f, split.CurrentMiddleSize, precision: 1);
        Assert.Equal(1000f, split.CurrentTrailingSize, precision: 1);

        // Render Liquid Glass Dark after collapse
        LayoutAndRender(split, 1000f, 600f, MacTheme.Dark(MacVisualStyle.LiquidGlass));

        // Vertical 2-pane mode (MiddlePane == null) uses ResizeVertical cursor
        var vertSplit = new MacSplitView(MacOrientation.Vertical)
        {
            LeadingPane = new MacLabel("Top Editor"),
            TrailingPane = new MacLabel("Bottom Console"),
            LeadingWidth = 300f
        };
        LayoutAndRender(vertSplit, 600f, 500f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Equal(0, vertSplit.HitTestDivider(new MacPoint(200f, 300.5f)));
        var vPress = new MacPointerEventArgs(new MacPoint(200f, 300.5f), MacPointerButton.Left);
        vertSplit.OnPointerPressed(vPress);
        Assert.True(vPress.Handled);
        Assert.Equal(MacCursorType.ResizeVertical, vertSplit.Cursor);
        vertSplit.OnPointerMoved(new MacPointerEventArgs(new MacPoint(200f, 250.5f), MacPointerButton.Left));
        vertSplit.OnPointerReleased(new MacPointerEventArgs(new MacPoint(200f, 250.5f), MacPointerButton.Left));
        Assert.Equal(250f, vertSplit.LeadingWidth, precision: 1);
        Assert.True(sizeEvents.Count >= 3);
    }

    // -------------------------------------------------------------------------
    // 4. MacKeyRecorder
    // -------------------------------------------------------------------------

    [Fact]
    public void MacKeyRecorder_FormatsGesturesRecordsShortcutsHandlesEscapeBackspaceAndDualThemes()
    {
        string prevLang = MacLocalization.Current.CurrentLanguage;
        try
        {
            // MacKeyGesture formatting
            Assert.True(MacKeyGesture.Empty.IsEmpty);
            Assert.Equal(string.Empty, MacKeyGesture.Empty.FormatDisplay(true));

            var cmdShiftK = new MacKeyGesture(MacKey.K, MacKeyModifiers.Meta | MacKeyModifiers.Shift);
            Assert.Equal("⌘⇧K", cmdShiftK.FormatDisplay(macSymbols: true));
            Assert.Equal(new[] { "⌘", "⇧", "K" }, cmdShiftK.GetKeycapTokens(macSymbols: true));

            var ctrlShiftK = new MacKeyGesture(MacKey.K, MacKeyModifiers.Control | MacKeyModifiers.Shift);
            Assert.Equal("Ctrl+Shift+K", ctrlShiftK.FormatDisplay(macSymbols: false));

            var f5Gesture = new MacKeyGesture(MacKey.F5, MacKeyModifiers.Alt);
            Assert.Equal("⌥F5", f5Gesture.FormatDisplay(true));
            Assert.Equal("Alt+F5", f5Gesture.FormatDisplay(false));

            var spaceGesture = new MacKeyGesture(MacKey.Space, MacKeyModifiers.Meta);
            Assert.Equal("⌘Space", spaceGesture.FormatDisplay(true));

            var recorder = new MacKeyRecorder
            {
                UseMacSymbols = true,
                RequireModifier = true
            };

            // Localized defaults
            MacLocalization.Current.CurrentLanguage = MacLocalization.ChineseSimplified;
            Assert.Equal("录制快捷键", recorder.Placeholder);
            Assert.Equal("按下快捷键...", recorder.RecordingPrompt);
            MacLocalization.Current.CurrentLanguage = MacLocalization.English;
            Assert.Equal("Record Shortcut", recorder.Placeholder);
            Assert.Equal("Type Shortcut...", recorder.RecordingPrompt);

            var gestures = new List<MacKeyGesture>();
            var recordingStates = new List<bool>();
            recorder.GestureChanged += g => gestures.Add(g);
            recorder.RecordingChanged += r => recordingStates.Add(r);

            // Idle empty render in Classic Light
            RecordingCanvas emptyCanvas = LayoutAndRender(recorder, 220f, 32f, MacTheme.Light(MacVisualStyle.Classic));
            Assert.Contains(emptyCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Record Shortcut");

            // Clicking recorder starts recording
            recorder.OnPointerPressed(new MacPointerEventArgs(new MacPoint(100f, 16f), MacPointerButton.Left));
            recorder.OnPointerReleased(new MacPointerEventArgs(new MacPoint(100f, 16f), MacPointerButton.Left));
            Assert.True(recorder.IsRecording);
            Assert.Equal(new[] { true }, recordingStates);

            // Pulse animation + Recording render in Liquid Glass Dark
            recorder.OnAnimationTick(0.25);
            RecordingCanvas recordingCanvas = LayoutAndRender(recorder, 220f, 32f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.Contains(recordingCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Type Shortcut...");

            // Bare key rejected when RequireModifier == true
            recorder.OnKeyDown(new MacKeyEventArgs(MacKey.K, MacKeyModifiers.None));
            Assert.True(recorder.IsRecording);
            Assert.True(recorder.Gesture.IsEmpty);

            // Escape cancels recording without mutating Gesture
            recorder.OnKeyDown(new MacKeyEventArgs(MacKey.Escape, MacKeyModifiers.None));
            Assert.False(recorder.IsRecording);
            Assert.True(recorder.Gesture.IsEmpty);

            // Enter starts recording, then Meta+Shift+K commits shortcut & exits recording
            recorder.OnKeyDown(new MacKeyEventArgs(MacKey.Enter, MacKeyModifiers.None));
            Assert.True(recorder.IsRecording);
            recorder.OnKeyDown(new MacKeyEventArgs(MacKey.K, MacKeyModifiers.Meta | MacKeyModifiers.Shift));
            Assert.False(recorder.IsRecording);
            Assert.Equal(cmdShiftK, recorder.Gesture);
            Assert.Single(gestures);

            // Render keycap pills (⌘, ⇧, K) in Liquid Glass Dark and Classic Light
            RecordingCanvas pillDark = LayoutAndRender(recorder, 220f, 32f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
            Assert.Contains(pillDark.Records, r => r.Command == "DrawText" && r.Detail == "⌘");
            Assert.Contains(pillDark.Records, r => r.Command == "DrawText" && r.Detail == "⇧");
            Assert.Contains(pillDark.Records, r => r.Command == "DrawText" && r.Detail == "K");

            LayoutAndRender(recorder, 220f, 32f, MacTheme.Light(MacVisualStyle.Classic));

            // Recording + Backspace (no modifiers) clears gesture
            recorder.StartRecording();
            recorder.OnKeyDown(new MacKeyEventArgs(MacKey.Backspace, MacKeyModifiers.None));
            Assert.False(recorder.IsRecording);
            Assert.True(recorder.Gesture.IsEmpty);
            Assert.Equal(2, gestures.Count);
        }
        finally
        {
            MacLocalization.Current.CurrentLanguage = prevLang;
        }
    }

    // -------------------------------------------------------------------------
    // 5. MacStatusBar
    // -------------------------------------------------------------------------

    [Fact]
    public void MacStatusBar_SupportsThreeZonesClickableItemsZoomControlActivityBadgeAndDualThemes()
    {
        int branchClicks = 0;
        var clickedIds = new List<string>();
        var zoomValues = new List<int>();

        var statusBar = new MacStatusBar
        {
            ShowZoomControl = true,
            ZoomPercent = 100,
            IsBusy = true,
            ActivityText = "Indexing..."
        }
        .AddLeftItem("branch", "main", MacIconGlyph.Layers, MacSystemColors.SystemGreen.Light, onClick: () => branchClicks++, tooltip: "Git Branch")
        .AddCenterItem("selection", "3 items selected", MacIconGlyph.Info)
        .AddRightItem("encoding", "UTF-8", isClickable: true);

        statusBar.LeftSlot = new MacLabel("Slot") { Width = 36f };
        statusBar.ItemClicked += item => clickedIds.Add(item.Id);
        statusBar.ZoomChanged += z => zoomValues.Add(z);

        Assert.Single(statusBar.LeftItems);
        Assert.Single(statusBar.CenterItems);
        Assert.Single(statusBar.RightItems);

        // Measure checks compact 26-28px macOS height
        statusBar.LocalTheme = MacTheme.Light(MacVisualStyle.Classic);
        MacSize classicMeasured = statusBar.Measure(new MacSize(800f, 100f));
        Assert.InRange(classicMeasured.Height, 26f, 28f);

        statusBar.OnAnimationTick(0.15);
        RecordingCanvas classicCanvas = LayoutAndRender(statusBar, 800f, 26f, MacTheme.Light(MacVisualStyle.Classic));
        Assert.Contains(classicCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Indexing...");
        Assert.Contains(classicCanvas.Records, r => r.Command == "DrawText" && r.Detail == "main");
        Assert.Contains(classicCanvas.Records, r => r.Command == "DrawText" && r.Detail == "3 items selected");
        Assert.Contains(classicCanvas.Records, r => r.Command == "DrawText" && r.Detail == "UTF-8");
        Assert.Contains(classicCanvas.Records, r => r.Command == "DrawText" && r.Detail == "100%");

        // Liquid Glass Dark render
        RecordingCanvas glassCanvas = LayoutAndRender(statusBar, 800f, 28f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(glassCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(glassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "main");

        // Keyboard zoom controls (+ / -) and clickable item activation
        statusBar.OnKeyDown(new MacKeyEventArgs(MacKey.Equal));
        Assert.Equal(125, statusBar.ZoomPercent);
        statusBar.OnKeyDown(new MacKeyEventArgs(MacKey.Minus));
        Assert.Equal(100, statusBar.ZoomPercent);
        Assert.Equal(new[] { 125, 100 }, zoomValues);

        statusBar.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        statusBar.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(1, branchClicks);
        Assert.Equal(new[] { "branch" }, clickedIds);

        // UpdateItemText & RemoveItem
        Assert.True(statusBar.UpdateItemText("encoding", "UTF-16"));
        Assert.Equal("UTF-16", statusBar.RightItems[0].Text);
        Assert.True(statusBar.RemoveItem("encoding"));
        Assert.Empty(statusBar.RightItems);
    }
}
