using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Overlay;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave2;

public sealed class MenusAndOverlaysTests
{
    private static MacPopupLayer CreateSizedLayer(float width = 900f, float height = 640f, MacTheme? theme = null)
    {
        var layer = new MacPopupLayer();
        if (theme != null)
            layer.LocalTheme = theme;
        layer.Measure(new MacSize(width, height));
        layer.Arrange(new MacRect(0f, 0f, width, height));
        return layer;
    }

    private static RecordingCanvas RenderAndAssertBalanced(MacElement element)
    {
        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    // -------------------------------------------------------------------------
    // 1. MacPopup
    // -------------------------------------------------------------------------

    [Fact]
    public void MacPopup_OpensRendersLightDismissesAndClosesViaEscapeAndOwnerAnchor()
    {
        var root = new MacWindowRoot(MacTheme.Light(MacVisualStyle.LiquidGlass));
        var trigger = new MacPushButton("Show Details") { Width = 130f, Height = 30f };
        root.Content = trigger;
        root.Measure(new MacSize(900f, 640f));
        root.Arrange(new MacRect(0f, 0f, 900f, 640f));

        int opened = 0;
        int closed = 0;
        var popup = new MacPopup(new MacLabel("Quick Info Panel"))
        {
            Placement = MacPopupPlacement.BottomStart,
            Offset = 6f,
            LightDismiss = true,
            CloseOnEscape = true
        };
        popup.Opened += () => opened++;
        popup.Closed += () => closed++;

        Assert.False(popup.IsOpen);
        Assert.True(popup.Open(trigger));
        Assert.True(popup.IsOpen);
        Assert.NotNull(popup.ActiveEntry);
        Assert.Equal(1, opened);
        Assert.True(root.PopupLayer.HasOpenPopups);

        RecordingCanvas canvas = RenderAndAssertBalanced(root.PopupLayer);
        Assert.True(canvas.HasCommand("DrawShadow"));
        Assert.True(canvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Quick Info Panel");

        // Escape closes open popup cleanly
        var esc = new MacKeyEventArgs(MacKey.Escape);
        root.PopupLayer.OnKeyDown(esc);
        Assert.True(esc.Handled);
        Assert.False(popup.IsOpen);
        Assert.Null(popup.ActiveEntry);
        Assert.Equal(1, closed);

        // Reopen in dark theme and test outside light-dismiss click
        popup.LocalTheme = MacTheme.Dark(MacVisualStyle.LiquidGlass);
        popup.Open(root.PopupLayer, new MacRect(100f, 100f, 120f, 30f));
        Assert.True(popup.IsOpen);
        RenderAndAssertBalanced(root.PopupLayer);

        var outsideClick = new MacPointerEventArgs(new MacPoint(860f, 600f), MacPointerButton.Left);
        root.PopupLayer.OnPointerPressed(outsideClick);
        Assert.True(outsideClick.Handled);
        Assert.False(popup.IsOpen);
        Assert.Equal(2, closed);
    }

    // -------------------------------------------------------------------------
    // 2. MacPopover (Directional Arrow & Viewport Flip)
    // -------------------------------------------------------------------------

    [Theory]
    [InlineData(MacPopupPlacement.BottomCenter)]
    [InlineData(MacPopupPlacement.TopCenter)]
    [InlineData(MacPopupPlacement.RightStart)]
    [InlineData(MacPopupPlacement.LeftStart)]
    public void MacPopover_RendersDirectionalArrowAndHeaderAcrossAllPlacements(MacPopupPlacement placement)
    {
        MacPopupLayer layer = CreateSizedLayer(900f, 640f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        var popover = new MacPopover("Display Profile", new MacLabel("P3 Wide Color Gamut"))
        {
            Subtitle = "Calibrated for Liquid Glass",
            Placement = placement,
            ShowArrow = true,
            ArrowSize = 10f
        };

        popover.Open(layer, new MacRect(400f, 280f, 100f, 32f));
        Assert.True(popover.IsOpen);

        RecordingCanvas withArrow = RenderAndAssertBalanced(layer);
        Assert.True(withArrow.HasCommand("DrawBackdropBlur"));
        Assert.True(withArrow.HasCommand("DrawShadow"));
        Assert.True(withArrow.CountCommands("DrawPath") >= 2); // fill + stroke beak paths
        Assert.Contains(withArrow.Records, r => r.Command == "DrawText" && r.Detail == "Display Profile");
        Assert.Contains(withArrow.Records, r => r.Command == "DrawText" && r.Detail == "Calibrated for Liquid Glass");
        Assert.Contains(withArrow.Records, r => r.Command == "DrawText" && r.Detail == "P3 Wide Color Gamut");

        // Disabling ShowArrow removes directional beak DrawPath calls
        popover.ShowArrow = false;
        RecordingCanvas withoutArrow = RenderAndAssertBalanced(layer);
        Assert.Equal(0, withoutArrow.CountCommands("DrawPath"));

        popover.Close();
        Assert.False(popover.IsOpen);
    }

    [Fact]
    public void MacPopover_AutoFlipsPlacementWhenNearBottomEdge()
    {
        MacPopupLayer layer = CreateSizedLayer(800f, 600f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        var popover = new MacPopover("Near Bottom", new MacLabel("Flipped upward cleanly"))
        {
            Placement = MacPopupPlacement.BottomCenter,
            ShowArrow = true
        };

        int opened = 0;
        int closed = 0;
        popover.Opened += () => opened++;
        popover.Closed += () => closed++;

        popover.Open(layer, new MacRect(340f, 560f, 120f, 28f));
        Assert.Equal(1, opened);
        Assert.Equal(MacPopupPlacement.TopCenter, popover.ResolvedPlacement);

        RecordingCanvas canvas = RenderAndAssertBalanced(layer);
        Assert.True(canvas.CountCommands("DrawPath") >= 2);

        var esc = new MacKeyEventArgs(MacKey.Escape);
        popover.OnKeyDown(esc);
        Assert.True(esc.Handled);
        Assert.False(popover.IsOpen);
        Assert.Equal(1, closed);
    }

    // -------------------------------------------------------------------------
    // 3. MacMenuItem & MacContextMenu
    // -------------------------------------------------------------------------

    [Fact]
    public void MacMenuItem_FactoriesPopulateAllPropertiesCorrectly()
    {
        bool invoked = false;
        MacMenuItem action = MacMenuItem.Action(
            title: "Duplicate",
            onClick: () => invoked = true,
            shortcutText: "⌘D",
            icon: MacIconGlyph.Layers,
            isDestructive: false,
            isChecked: true,
            isEnabled: true,
            id: "dup");

        Assert.Equal("dup", action.Id);
        Assert.Equal("Duplicate", action.Title);
        Assert.Equal("⌘D", action.ShortcutText);
        Assert.Equal(MacIconGlyph.Layers, action.Icon);
        Assert.True(action.IsChecked);
        Assert.True(action.IsEnabled);
        Assert.False(action.IsSeparator);
        Assert.False(action.IsDestructive);
        Assert.False(action.HasSubItems);

        action.OnClick?.Invoke();
        Assert.True(invoked);

        MacMenuItem sep = MacMenuItem.Separator();
        Assert.True(sep.IsSeparator);
        Assert.False(sep.IsEnabled);

        MacMenuItem sub = MacMenuItem.Submenu("Share", new[]
        {
            MacMenuItem.Action("AirDrop"),
            MacMenuItem.Action("Mail")
        }, icon: MacIconGlyph.Sparkles);
        Assert.True(sub.HasSubItems);
        Assert.Equal(2, sub.SubItems.Count);
    }

    [Fact]
    public void MacContextMenu_SupportsKeyboardNavigationInvocationAndNestedSubmenuInPopupLayer()
    {
        MacPopupLayer layer = CreateSizedLayer(900f, 640f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        int copyClicks = 0;
        int exportPdfClicks = 0;
        var invokedTitles = new List<string>();
        int closedCount = 0;

        var menu = new MacContextMenu();
        menu.AddItem("Copy", () => copyClicks++, shortcutText: "⌘C", icon: MacIconGlyph.Layers, isChecked: true);
        menu.AddSeparator();
        menu.AddItem("Disabled Action", isEnabled: false);
        menu.AddItem(MacMenuItem.Submenu("Export As", new[]
        {
            MacMenuItem.Action("PDF Document", () => exportPdfClicks++, shortcutText: "⇧⌘E"),
            MacMenuItem.Action("PNG Image")
        }));
        menu.AddItem("Delete", isDestructive: true, shortcutText: "⌫");

        menu.ItemInvoked += item => invokedTitles.Add(item.Title);
        menu.Closed += () => closedCount++;

        menu.Show(layer, new MacPoint(180f, 140f));
        Assert.True(menu.IsOpen);
        Assert.Single(layer.Entries);

        // Down skips separator (index 1) and disabled item (index 2)
        menu.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.Equal(0, menu.HoveredIndex); // Copy

        menu.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.Equal(3, menu.HoveredIndex); // Export As (submenu)

        // Right arrow opens cascading submenu in MacPopupLayer
        menu.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.Equal(3, menu.OpenSubmenuIndex);
        Assert.NotNull(menu.OpenSubmenu);
        Assert.Equal(2, layer.Entries.Count);
        Assert.Equal(0, menu.OpenSubmenu!.HoveredIndex); // First selectable child pre-highlighted

        // Render both parent menu and nested submenu with balanced SaveDepth == 0
        RecordingCanvas bothCanvas = RenderAndAssertBalanced(layer);
        Assert.True(bothCanvas.CountCommands("DrawBackdropBlur") >= 2);
        Assert.Contains(bothCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Copy");
        Assert.Contains(bothCanvas.Records, r => r.Command == "DrawText" && r.Detail == "⌘C");
        Assert.Contains(bothCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Export As");
        Assert.Contains(bothCanvas.Records, r => r.Command == "DrawText" && r.Detail == "PDF Document");

        // Left arrow on child submenu closes ONLY the child submenu
        menu.OpenSubmenu!.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Null(menu.OpenSubmenu);
        Assert.Equal(-1, menu.OpenSubmenuIndex);
        Assert.Single(layer.Entries);
        Assert.True(menu.IsOpen);

        // Reopen submenu and invoke "PDF Document" via Enter -> fires callback, bubbles ItemInvoked, closes entire menu stack
        menu.OnKeyDown(new MacKeyEventArgs(MacKey.Right));
        Assert.NotNull(menu.OpenSubmenu);
        menu.OpenSubmenu!.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));

        Assert.Equal(1, exportPdfClicks);
        Assert.Equal(new[] { "PDF Document" }, invokedTitles);
        Assert.False(menu.IsOpen);
        Assert.False(layer.HasOpenPopups);
        Assert.Equal(1, closedCount);

        // Reopen menu, navigate Up to last item ("Delete"), Home to first ("Copy"), and invoke via Space
        menu.Show(layer, new MacPoint(180f, 140f));
        menu.OnKeyDown(new MacKeyEventArgs(MacKey.Up));
        Assert.Equal(4, menu.HoveredIndex);
        menu.OnKeyDown(new MacKeyEventArgs(MacKey.Home));
        Assert.Equal(0, menu.HoveredIndex);
        menu.OnKeyDown(new MacKeyEventArgs(MacKey.Space));
        Assert.Equal(1, copyClicks);
        Assert.False(menu.IsOpen);
    }

    // -------------------------------------------------------------------------
    // 4. MacMenuBar
    // -------------------------------------------------------------------------

    [Fact]
    public void MacMenuBar_OpensSwitchesMenusOnHoverAndKeyboardAndBubblesItemInvoked()
    {
        MacPopupLayer layer = CreateSizedLayer(900f, 640f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        int newFileClicks = 0;
        var invokedItems = new List<string>();
        var activeHistory = new List<int>();

        var bar = new MacMenuBar { PopupLayer = layer };
        bar.AddMenu(new MacMenuBarItem("MacUI", new[]
        {
            MacMenuItem.Action("About MacUI.Sharp")
        }, isAppMenu: true));
        bar.AddMenu("File", new[]
        {
            MacMenuItem.Action("New Window", () => newFileClicks++, shortcutText: "⌘N"),
            MacMenuItem.Separator(),
            MacMenuItem.Action("Close", shortcutText: "⌘W")
        });
        bar.AddMenu("Edit", new[]
        {
            MacMenuItem.Action("Undo", shortcutText: "⌘Z"),
            MacMenuItem.Action("Redo", shortcutText: "⇧⌘Z")
        });

        bar.ItemInvoked += item => invokedItems.Add(item.Title);
        bar.ActiveMenuChanged += idx => activeHistory.Add(idx);

        bar.Measure(new MacSize(900f, MacMenuBar.DefaultHeight));
        bar.Arrange(new MacRect(0f, 0f, 900f, MacMenuBar.DefaultHeight));

        RecordingCanvas idleCanvas = RenderAndAssertBalanced(bar);
        Assert.Contains(idleCanvas.Records, r => r.Command == "DrawText" && r.Detail == "MacUI");
        Assert.Contains(idleCanvas.Records, r => r.Command == "DrawText" && r.Detail == "File");
        Assert.Contains(idleCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Edit");

        // Open File menu (index 1)
        bar.OpenMenu(1);
        Assert.Equal(1, bar.ActiveMenuIndex);
        Assert.NotNull(bar.ActiveContextMenu);
        Assert.True(layer.HasOpenPopups);

        RecordingCanvas openBarCanvas = RenderAndAssertBalanced(bar);
        Assert.True(openBarCanvas.HasCommand("DrawRoundRect")); // active accent pill
        RenderAndAssertBalanced(layer);

        // Hovering over "Edit" header while "File" is open seamlessly switches to "Edit" (index 2)
        DrawRecord editText = openBarCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "Edit");
        bar.OnPointerMoved(new MacPointerEventArgs(editText.Bounds.Center));
        Assert.Equal(2, bar.ActiveMenuIndex);
        Assert.NotNull(bar.ActiveContextMenu);

        // Keyboard Left on menu bar switches back to File (index 1)
        bar.OnKeyDown(new MacKeyEventArgs(MacKey.Left));
        Assert.Equal(1, bar.ActiveMenuIndex);

        // Invoke "New Window" from active dropdown -> bubbles ItemInvoked and closes menu bar dropdown
        Assert.True(bar.ActiveContextMenu!.InvokeItem(0));
        Assert.Equal(1, newFileClicks);
        Assert.Equal(new[] { "New Window" }, invokedItems);
        Assert.Equal(-1, bar.ActiveMenuIndex);
        Assert.Null(bar.ActiveContextMenu);
        Assert.False(layer.HasOpenPopups);

        // Clicking an open menu header toggles it closed
        bar.OpenMenu(0);
        Assert.Equal(0, bar.ActiveMenuIndex);
        DrawRecord appText = openBarCanvas.Records.First(r => r.Command == "DrawText" && r.Detail == "MacUI");
        bar.OnPointerPressed(new MacPointerEventArgs(appText.Bounds.Center, MacPointerButton.Left));
        Assert.Equal(-1, bar.ActiveMenuIndex);
        Assert.Contains(1, activeHistory);
        Assert.Contains(2, activeHistory);
        Assert.Contains(-1, activeHistory);
    }

    // -------------------------------------------------------------------------
    // 5. MacCommandPalette (⌘K)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacCommandPalette_FuzzyFiltersNavigatesExecutesAndDismissesWithEscape()
    {
        MacPopupLayer layer = CreateSizedLayer(1024f, 700f, MacTheme.Dark(MacVisualStyle.LiquidGlass));

        var executedIds = new List<string>();
        var eventIds = new List<string>();
        int dismissCount = 0;

        var palette = new MacCommandPalette(new[]
        {
            new MacCommandPaletteItem("new-file", "New File", Category: "File", Shortcut: "⌘N", Icon: MacIconGlyph.Plus, Execute: () => executedIds.Add("new-file")),
            new MacCommandPaletteItem("toggle-theme", "Toggle Dark Mode", Category: "Appearance", Shortcut: "⇧⌘D", Icon: MacIconGlyph.Sparkles, Execute: () => executedIds.Add("toggle-theme")),
            new MacCommandPaletteItem("open-settings", "Open System Settings", Category: "Preferences", Shortcut: "⌘,", Icon: MacIconGlyph.Settings, Execute: () => executedIds.Add("open-settings")),
            new MacCommandPaletteItem("find-project", "Find in Project", Category: "Search", Shortcut: "⇧⌘F", Icon: MacIconGlyph.Search, Execute: () => executedIds.Add("find-project"))
        });

        palette.ItemExecuted += item => eventIds.Add(item.Id);
        palette.DismissRequested += () => dismissCount++;

        palette.Open(layer);
        Assert.True(palette.IsOpen);
        Assert.Equal(4, palette.FilteredItems.Count);
        Assert.Equal(0, palette.SelectedIndex);

        RecordingCanvas fullCanvas = RenderAndAssertBalanced(layer);
        Assert.True(fullCanvas.HasCommand("DrawBackdropBlur"));
        Assert.True(fullCanvas.HasCommand("DrawShadow"));
        Assert.Contains(fullCanvas.Records, r => r.Command == "DrawText" && r.Detail == "New File");
        Assert.Contains(fullCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Appearance");

        // Fuzzy subsequence filtering: "tdm" matches "Toggle Dark Mode"
        palette.OnTextInput(new MacTextInputEventArgs("tdm"));
        Assert.Equal("tdm", palette.Query);
        Assert.Single(palette.FilteredItems);
        Assert.Equal("toggle-theme", palette.FilteredItems[0].Id);
        Assert.Equal(0, palette.SelectedIndex);

        // Non-matching query displays empty state cleanly
        palette.Query = "zzzz-no-match";
        Assert.Empty(palette.FilteredItems);
        Assert.Equal(-1, palette.SelectedIndex);
        RecordingCanvas emptyCanvas = RenderAndAssertBalanced(layer);
        Assert.Contains(emptyCanvas.Records, r => r.Command == "DrawText" && r.Detail == palette.EmptyStateText);

        // Clear query, navigate Down -> Down -> Up -> index 1 ("Toggle Dark Mode"), then Enter to execute
        palette.Query = string.Empty;
        Assert.Equal(4, palette.FilteredItems.Count);
        palette.OnKeyDown(new MacKeyEventArgs(MacKey.Down)); // index 1
        palette.OnKeyDown(new MacKeyEventArgs(MacKey.Down)); // index 2
        palette.OnKeyDown(new MacKeyEventArgs(MacKey.Up));   // index 1
        Assert.Equal(1, palette.SelectedIndex);
        Assert.Equal("toggle-theme", palette.SelectedItem?.Id);

        var enterArgs = new MacKeyEventArgs(MacKey.Enter);
        palette.OnKeyDown(enterArgs);
        Assert.True(enterArgs.Handled);
        Assert.Equal(new[] { "toggle-theme" }, executedIds);
        Assert.Equal(new[] { "toggle-theme" }, eventIds);
        Assert.False(palette.IsOpen);
        Assert.False(layer.HasOpenPopups);

        // Reopen and verify Escape dismisses cleanly
        int dismissBeforeEsc = dismissCount;
        palette.Open(layer);
        Assert.True(palette.IsOpen);
        var escArgs = new MacKeyEventArgs(MacKey.Escape);
        palette.OnKeyDown(escArgs);
        Assert.True(escArgs.Handled);
        Assert.False(palette.IsOpen);
        Assert.Equal(dismissBeforeEsc + 1, dismissCount);
    }
}
