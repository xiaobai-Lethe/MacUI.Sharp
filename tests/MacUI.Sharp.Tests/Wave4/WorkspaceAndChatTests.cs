using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave4;

public sealed class WorkspaceAndChatTests
{
    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 1040f,
        float height = 680f,
        MacTheme? theme = null)
    {
        if (theme != null)
            element.LocalTheme = theme;

        element.Measure(new MacSize(width, height));
        element.Arrange(new MacRect(0f, 0f, width, height));

        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    // -------------------------------------------------------------------------
    // 1. MacDockWorkspace: Left/Center/Right/Bottom Panes, Tabs, Close, Zones & Splitters
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDockWorkspace_ManagesAllFourZonesTabsClosingTogglingAndSplitterSizing()
    {
        var workspace = new MacDockWorkspace
        {
            LeftWidth = 220f,
            RightWidth = 240f,
            BottomHeight = 160f,
            MinPaneSize = 120f
        };

        var navContent = new MacLabel("Project Navigator Tree");
        var editorA = new MacLabel("Program.cs Source");
        var editorB = new MacLabel("MacChart.cs Source");
        var inspector = new MacLabel("Inspector Attributes");
        var console = new MacLabel("Build Console Output");

        workspace
            .AddPane(new MacDockPane("nav", "Navigator", navContent, MacDockZone.Left, MacIconGlyph.Folder, canClose: false))
            .AddPane(new MacDockPane("docA", "Program.cs", editorA, MacDockZone.Center, MacIconGlyph.Layers, canClose: true))
            .AddPane(new MacDockPane("docB", "MacChart.cs", editorB, MacDockZone.Center, MacIconGlyph.Layers, canClose: true))
            .AddPane(new MacDockPane("insp", "Inspector", inspector, MacDockZone.Right, MacIconGlyph.Settings, canClose: false))
            .AddPane(new MacDockPane("out", "Console", console, MacDockZone.Bottom, MacIconGlyph.Sparkles, canClose: true));

        Assert.Equal(5, workspace.Panes.Count);
        Assert.Single(workspace.LeftPanes);
        Assert.Equal(2, workspace.CenterPanes.Count);
        Assert.Single(workspace.RightPanes);
        Assert.Single(workspace.BottomPanes);

        // First center pane is active by default
        Assert.Equal("docA", workspace.ActiveCenterPaneId);
        Assert.True(editorA.IsVisible);
        Assert.False(editorB.IsVisible);

        var activeChanges = new List<string>();
        var closedPanes = new List<string>();
        var zoneChanges = new List<(MacDockZone Zone, bool Visible)>();
        workspace.ActivePaneChanged += p => activeChanges.Add(p.Id);
        workspace.PaneClosed += p => closedPanes.Add(p.Id);
        workspace.ZoneVisibilityChanged += (z, v) => zoneChanges.Add((z, v));

        RecordingCanvas initialCanvas = LayoutAndRender(workspace, 1080f, 700f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Navigator");
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Program.cs");
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "MacChart.cs");
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Inspector");
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Console");
        Assert.Contains(initialCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Program.cs Source");

        // Tab switching inside Center zone
        Assert.True(workspace.ActivatePane("docB"));
        Assert.Equal("docB", workspace.ActiveCenterPaneId);
        Assert.False(editorA.IsVisible);
        Assert.True(editorB.IsVisible);
        Assert.Equal(new[] { "docB" }, activeChanges);

        RecordingCanvas switchedCanvas = LayoutAndRender(workspace, 1080f, 700f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(switchedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "MacChart.cs Source");

        // Closing non-closable pane fails; closing active closable tab falls back to remaining tab
        Assert.False(workspace.ClosePane("nav"));
        Assert.True(workspace.ClosePane("docB"));
        Assert.Equal(new[] { "docB" }, closedPanes);
        Assert.Single(workspace.CenterPanes);
        Assert.Equal("docA", workspace.ActiveCenterPaneId);
        Assert.True(editorA.IsVisible);

        // Toggle zone visibility hides and reveals Right Inspector & Bottom Console
        Assert.False(workspace.ToggleZone(MacDockZone.Right));
        Assert.False(workspace.IsZoneVisible(MacDockZone.Right));
        Assert.False(inspector.IsVisible);

        Assert.True(workspace.ToggleZone(MacDockZone.Right));
        Assert.True(workspace.IsZoneVisible(MacDockZone.Right));
        Assert.True(inspector.IsVisible);
        Assert.Equal(2, zoneChanges.Count);

        // Programmatic zone sizing respects MinPaneSize clamping
        workspace.SetZoneSize(MacDockZone.Left, 50f);
        Assert.Equal(120f, workspace.LeftWidth, precision: 2);
        workspace.SetZoneSize(MacDockZone.Left, 220f);
        LayoutAndRender(workspace, 1080f, 700f, MacTheme.Light(MacVisualStyle.Classic));

        // Interactive Left splitter drag from x=220 to x=290 resizes LeftWidth cleanly
        var pressLeftSplitter = new MacPointerEventArgs(new MacPoint(220f, 320f), MacPointerButton.Left);
        workspace.OnPointerPressed(pressLeftSplitter);
        Assert.True(pressLeftSplitter.Handled);
        Assert.Equal(MacCursorType.ResizeHorizontal, workspace.Cursor);

        workspace.OnPointerMoved(new MacPointerEventArgs(new MacPoint(290f, 320f), MacPointerButton.Left));
        workspace.OnPointerReleased(new MacPointerEventArgs(new MacPoint(290f, 320f), MacPointerButton.Left));
        Assert.Equal(290f, workspace.LeftWidth, precision: 2);

        // Interactive Bottom splitter drag upward resizes BottomHeight cleanly
        float bottomSplitterY = 700f - workspace.BottomHeight;
        var pressBottomSplitter = new MacPointerEventArgs(new MacPoint(520f, bottomSplitterY), MacPointerButton.Left);
        workspace.OnPointerPressed(pressBottomSplitter);
        Assert.True(pressBottomSplitter.Handled);
        Assert.Equal(MacCursorType.ResizeVertical, workspace.Cursor);

        workspace.OnPointerMoved(new MacPointerEventArgs(new MacPoint(520f, bottomSplitterY - 50f), MacPointerButton.Left));
        workspace.OnPointerReleased(new MacPointerEventArgs(new MacPoint(520f, bottomSplitterY - 50f), MacPointerButton.Left));
        Assert.Equal(210f, workspace.BottomHeight, precision: 2);

        LayoutAndRender(workspace, 1080f, 700f, MacTheme.Dark(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 2. MacFileDialogView: OpenFile / SaveFile / SelectFolder, Nav, Filters, Confirm/Cancel
    // -------------------------------------------------------------------------

    [Fact]
    public void MacFileDialogView_WithVirtualFileSystem_SupportsAllModesNavigationFilteringAndConfirmCancel()
    {
        var vfs = new VirtualFileSystemProvider(populateSampleData: false);
        vfs
            .AddDirectory("/Workspace/Docs")
            .AddDirectory("/Workspace/Docs/Specs")
            .AddFile("/Workspace/Docs/Guide.md", 4096)
            .AddFile("/Workspace/Docs/Logo.png", 18400)
            .AddFile("/Workspace/Docs/Schema.json", 2048)
            .AddFile("/Workspace/Docs/Specs/HIG.pdf", 96000)
            .AddFavorite("Workspace", "/Workspace", MacIconGlyph.Folder)
            .AddFavorite("Docs", "/Workspace/Docs", MacIconGlyph.Layers);

        var dialog = new MacFileDialogView(vfs, MacFileDialogMode.OpenFile);

        var confirmedPaths = new List<string?>();
        int cancelCount = 0;
        var dirHistory = new List<string>();
        dialog.Confirmed += p => confirmedPaths.Add(p);
        dialog.Cancelled += () => cancelCount++;
        dialog.DirectoryChanged += d => dirHistory.Add(d);

        // Starts at first favorite (/Workspace)
        Assert.Equal("/Workspace", dialog.CurrentDirectory);
        Assert.Single(dialog.Entries);
        Assert.True(dialog.Entries[0].IsDirectory);

        // Navigate into /Workspace/Docs
        Assert.True(dialog.NavigateTo("/Workspace/Docs"));
        Assert.Equal("/Workspace/Docs", dialog.CurrentDirectory);
        Assert.Equal(4, dialog.Entries.Count); // Specs folder + 3 files

        // Extension filter restricts visible files while preserving folders for navigation
        dialog.AllowedExtensions = new[] { ".md", ".json" };
        Assert.Equal(3, dialog.Entries.Count); // Specs folder + Guide.md + Schema.json
        Assert.DoesNotContain(dialog.Entries, e => e.Name == "Logo.png");

        // Search filter narrows entries case-insensitively
        dialog.SearchQuery = "guide";
        Assert.Single(dialog.Entries);
        Assert.Equal("Guide.md", dialog.Entries[0].Name);

        // Clear search & select file -> Confirm() in OpenFile mode raises Confirmed with file path
        dialog.SearchQuery = string.Empty;
        MacFileEntry guideEntry = dialog.Entries.First(e => e.Name == "Guide.md");
        dialog.SelectEntry(guideEntry);
        Assert.Equal("/Workspace/Docs/Guide.md", dialog.SelectedPath);

        dialog.Confirm();
        Assert.Single(confirmedPaths);
        Assert.Equal("/Workspace/Docs/Guide.md", confirmedPaths[0]);

        // Render OpenFile sheet in Light Liquid Glass (SaveDepth == 0)
        RecordingCanvas openCanvas = LayoutAndRender(dialog, 780f, 480f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Guide.md");
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Open");

        // Navigate into subfolder then NavigateUp returns cleanly to /Workspace/Docs
        Assert.True(dialog.NavigateTo("/Workspace/Docs/Specs"));
        Assert.Equal("/Workspace/Docs/Specs", dialog.CurrentDirectory);
        Assert.True(dialog.NavigateUp());
        Assert.Equal("/Workspace/Docs", dialog.CurrentDirectory);

        // SaveFile mode builds Combined Directory + FileName path on Confirm
        dialog.AllowedExtensions = Array.Empty<string>();
        dialog.Mode = MacFileDialogMode.SaveFile;
        dialog.FileName = "ReleaseNotes.md";
        Assert.Equal("/Workspace/Docs/ReleaseNotes.md", dialog.SelectedPath);

        RecordingCanvas saveCanvas = LayoutAndRender(dialog, 780f, 500f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(saveCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Save");
        Assert.Contains(saveCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Save As:");

        dialog.Confirm();
        Assert.Equal(2, confirmedPaths.Count);
        Assert.Equal("/Workspace/Docs/ReleaseNotes.md", confirmedPaths[1]);

        // SelectFolder mode resolves selected folder (or current directory when none selected)
        dialog.Mode = MacFileDialogMode.SelectFolder;
        dialog.SelectEntry(null);
        Assert.Equal("/Workspace/Docs", dialog.SelectedPath);
        dialog.Confirm();
        Assert.Equal(3, confirmedPaths.Count);
        Assert.Equal("/Workspace/Docs", confirmedPaths[2]);

        MacFileEntry specsFolder = dialog.Entries.First(e => e.IsDirectory && e.Name == "Specs");
        dialog.SelectEntry(specsFolder);
        dialog.Confirm();
        Assert.Equal(4, confirmedPaths.Count);
        Assert.Equal("/Workspace/Docs/Specs", confirmedPaths[3]);

        // Cancel raises Cancelled cleanly
        dialog.Cancel();
        Assert.Equal(1, cancelCount);
        Assert.True(dirHistory.Count >= 3);

        LayoutAndRender(dialog, 780f, 480f, MacTheme.Light(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 3. MacChatView: Incoming/Outgoing iMessage Bubbles, SendDraft & ScrollToBottom
    // -------------------------------------------------------------------------

    [Fact]
    public void MacChatView_RendersIncomingOutgoingBubbles_SendsDraftAndScrollsToBottom()
    {
        var chat = new MacChatView
        {
            ShowAvatars = true,
            ShowTimestamps = true,
            ShowInputBar = true,
            OutgoingSenderName = "Alex"
        };

        DateTime t0 = new(2026, 4, 10, 9, 41, 0);
        chat
            .AddMessage(new MacChatMessage(
                "m1",
                "Sarah Chen",
                "Morning! Did the Liquid Glass charts pass all 5 TFMs?",
                t0,
                isOutgoing: false,
                avatarColor: MacSystemColors.SystemPurple.Light,
                reactionEmoji: "👍"))
            .AddMessage(new MacChatMessage(
                "m2",
                "Alex",
                "Yes — 100% green across net48 and net8-11.",
                t0.AddMinutes(1),
                isOutgoing: true,
                status: MacChatMessageStatus.Read));

        var sentTexts = new List<string>();
        chat.MessageSent += text => sentTexts.Add(text);

        RecordingCanvas lightCanvas = LayoutAndRender(chat, 480f, 420f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Sarah Chen");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Morning! Did the Liquid Glass charts pass all 5 TFMs?");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Yes — 100% green across net48 and net8-11.");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Read");

        // Incoming bubble sits on the left side; outgoing bubble sits on the right side
        DrawRecord incomingText = lightCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Morning! Did the Liquid Glass charts pass all 5 TFMs?");
        DrawRecord outgoingText = lightCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Yes — 100% green across net48 and net8-11.");
        Assert.True(outgoingText.Bounds.X > incomingText.Bounds.X);

        // Sending empty/whitespace draft is a no-op
        chat.DraftText = "   ";
        Assert.Null(chat.SendDraft());
        Assert.Empty(sentTexts);

        // Populate enough messages to require scrolling, then SendDraft appends outgoing bubble & scrolls to bottom
        for (int i = 0; i < 12; i++)
        {
            chat.AddMessage(new MacChatMessage(
                "bulk-" + i.ToString(CultureInfo.InvariantCulture),
                i % 2 == 0 ? "Sarah Chen" : "Alex",
                "Conversation update message #" + i.ToString(CultureInfo.InvariantCulture),
                t0.AddMinutes(2 + i),
                isOutgoing: i % 2 == 1));
        }

        // Layout in compact viewport so MaxScrollOffsetY > 0, reset scroll to top
        LayoutAndRender(chat, 460f, 260f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(chat.MaxScrollOffsetY > 50f);
        chat.ScrollOffsetY = 0f;
        Assert.Equal(0f, chat.ScrollOffsetY, precision: 2);

        // SendDraft appends outgoing message, clears DraftText, raises MessageSent, and scrolls to bottom
        chat.DraftText = "Shipping Wave 4 today!";
        MacChatMessage? sent = chat.SendDraft();
        Assert.NotNull(sent);
        Assert.True(sent!.IsOutgoing);
        Assert.Equal("Shipping Wave 4 today!", sent.Content);
        Assert.Equal(string.Empty, chat.DraftText);
        Assert.Equal(new[] { "Shipping Wave 4 today!" }, sentTexts);
        Assert.Equal(chat.MaxScrollOffsetY, chat.ScrollOffsetY, precision: 2);

        RecordingCanvas bottomCanvas = LayoutAndRender(chat, 460f, 260f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(bottomCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Shipping Wave 4 today!");

        // Explicit ScrollToBottom after scrolling up returns cleanly to MaxScrollOffsetY
        chat.ScrollOffsetY = 0f;
        chat.ScrollToBottom();
        Assert.Equal(chat.MaxScrollOffsetY, chat.ScrollOffsetY, precision: 2);

        // Light Classic theme stays balanced (SaveDepth == 0)
        LayoutAndRender(chat, 460f, 260f, MacTheme.Light(MacVisualStyle.Classic));
    }
}
