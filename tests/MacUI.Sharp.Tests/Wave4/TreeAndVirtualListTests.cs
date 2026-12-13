using System.Diagnostics;
using System.Globalization;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Theme;
using Xunit;

namespace MacUI.Sharp.Tests.Wave4;

public sealed class TreeAndVirtualListTests
{
    private static MacWindowRoot HostInWindow(
        MacElement content,
        float width = 920f,
        float height = 640f,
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
        float width = 460f,
        float height = 320f,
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

    private static RecordingCanvas RenderRootBalanced(MacWindowRoot root)
    {
        var canvas = new RecordingCanvas();
        root.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    // -------------------------------------------------------------------------
    // 1. MacTreeNode: Hierarchy, Full Path, ColumnValues, Cycle Guard
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTreeNode_ManagesHierarchyFullPathColumnValuesAndPreventsCycles()
    {
        var root = new MacTreeNode("root", "Workspace", MacIconGlyph.Folder);
        var src = root.AddChild("src", "src", MacIconGlyph.Folder);
        var file = new MacTreeNode(
            "app",
            "Program.cs",
            MacIconGlyph.Layers,
            subtitle: "Entry point",
            columnValues: new Dictionary<string, string>
            {
                ["size"] = "4.2 KB",
                ["kind"] = "C# Source"
            });
        src.AddChild(file);

        Assert.True(root.HasChildren);
        Assert.Same(root, src.Parent);
        Assert.Same(src, file.Parent);
        Assert.Equal("Workspace / src / Program.cs", file.GetFullPath());
        Assert.Equal("Workspace > src > Program.cs", file.GetFullPath(" > "));
        Assert.Equal("4.2 KB", file.GetColumnValue("size"));
        Assert.Equal("C# Source", file.GetColumnValue("kind"));
        Assert.Equal(string.Empty, file.GetColumnValue("missing"));

        // Self-cycle and ancestor-cycle guards throw InvalidOperationException
        Assert.Throws<InvalidOperationException>(() => root.AddChild(root));
        Assert.Throws<InvalidOperationException>(() => file.AddChild(root));

        Assert.True(src.RemoveChild(file));
        Assert.Null(file.Parent);
        Assert.False(src.HasChildren);
    }

    // -------------------------------------------------------------------------
    // 2. MacTreeView: Expand/Collapse, Tri-State Cascade, Keyboard & Virtualization
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTreeView_ExpandCollapseUpdatesVisibleRows_CascadeCheckStatePropagates_AndKeyboardWorks()
    {
        var root = new MacTreeNode("proj", "MacUI.Sharp", MacIconGlyph.Folder);
        var controls = root.AddChild("ctrl", "Controls", MacIconGlyph.Folder);
        var grid = controls.AddChild("grid", "MacDataGrid.cs");
        var chart = controls.AddChild("chart", "MacChart.cs");
        var docs = root.AddChild("docs", "Docs", MacIconGlyph.Folder);

        var tree = new MacTreeView
        {
            ShowCheckBoxes = true,
            CascadeCheckState = true,
            ShowIndentGuides = true,
            RowHeight = 28f
        };
        tree.AddRoot(root);

        // Initially collapsed: only root is visible
        Assert.Single(tree.VisibleRows);
        Assert.Equal(0, tree.VisibleRows[0].Depth);

        var expandHistory = new List<(string Id, bool Expanded)>();
        tree.NodeExpandedChanged += (n, exp) => expandHistory.Add((n.Id, exp));

        tree.Expand(root);
        Assert.Equal(3, tree.VisibleRows.Count); // proj, ctrl, docs
        Assert.Equal(1, tree.VisibleRows[1].Depth);

        tree.Expand(controls);
        Assert.Equal(5, tree.VisibleRows.Count); // proj, ctrl, grid, chart, docs
        Assert.Equal(2, tree.VisibleRows[2].Depth);

        // Tri-state CascadeCheckState propagation:
        // Checking a single leaf sets parent (controls) and grandparent (proj) to Indeterminate
        tree.SetChecked(grid, true);
        Assert.Equal(MacCheckState.Checked, grid.CheckState);
        Assert.Equal(MacCheckState.Unchecked, chart.CheckState);
        Assert.Equal(MacCheckState.Indeterminate, controls.CheckState);
        Assert.Equal(MacCheckState.Indeterminate, root.CheckState);

        // Checking sibling leaf makes parent (controls) Checked; root stays Indeterminate because docs is Unchecked
        tree.SetChecked(chart, true);
        Assert.Equal(MacCheckState.Checked, controls.CheckState);
        Assert.Equal(MacCheckState.Indeterminate, root.CheckState);

        // Checking docs makes root Checked
        tree.SetChecked(docs, true);
        Assert.Equal(MacCheckState.Checked, root.CheckState);
        Assert.Equal(5, tree.GetCheckedNodes().Count);

        // Unchecking root cascades downward to every descendant
        tree.SetChecked(root, false);
        Assert.Equal(MacCheckState.Unchecked, root.CheckState);
        Assert.Equal(MacCheckState.Unchecked, controls.CheckState);
        Assert.Equal(MacCheckState.Unchecked, grid.CheckState);
        Assert.Equal(MacCheckState.Unchecked, chart.CheckState);
        Assert.Equal(MacCheckState.Unchecked, docs.CheckState);
        Assert.Empty(tree.GetCheckedNodes());

        // Keyboard navigation: Down, Left (collapse), Right (expand), Space (toggle checkbox)
        LayoutAndRender(tree, 340f, 240f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        tree.SelectNode(root);
        tree.OnKeyDown(new MacKeyEventArgs(MacKey.Down)); // -> controls
        Assert.Same(controls, tree.SelectedNode);

        tree.OnKeyDown(new MacKeyEventArgs(MacKey.Left)); // collapse controls
        Assert.False(controls.IsExpanded);
        Assert.Equal(3, tree.VisibleRows.Count);

        tree.OnKeyDown(new MacKeyEventArgs(MacKey.Right)); // expand controls
        Assert.True(controls.IsExpanded);
        Assert.Equal(5, tree.VisibleRows.Count);

        tree.OnKeyDown(new MacKeyEventArgs(MacKey.Right)); // move into first child (grid)
        Assert.Same(grid, tree.SelectedNode);

        tree.OnKeyDown(new MacKeyEventArgs(MacKey.Space)); // toggles checkbox on grid -> Checked
        Assert.Equal(MacCheckState.Checked, grid.CheckState);
        Assert.Equal(MacCheckState.Indeterminate, controls.CheckState);

        tree.OnKeyDown(new MacKeyEventArgs(MacKey.Up)); // -> controls
        Assert.Same(controls, tree.SelectedNode);

        tree.OnKeyDown(new MacKeyEventArgs(MacKey.Left)); // collapse controls
        tree.OnKeyDown(new MacKeyEventArgs(MacKey.Left)); // move up to parent (root)
        Assert.Same(root, tree.SelectedNode);

        Assert.True(expandHistory.Count >= 4);

        // Render both Light LiquidGlass and Dark Classic with SaveDepth == 0
        RecordingCanvas lightCanvas = LayoutAndRender(tree, 340f, 240f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "MacUI.Sharp");
        LayoutAndRender(tree, 340f, 240f, MacTheme.Dark(MacVisualStyle.Classic));
    }

    [Fact]
    public void MacTreeView_LargeHierarchy_VirtualizesVisibleRowsOnly()
    {
        var root = new MacTreeNode("root", "Root", MacIconGlyph.Folder) { IsExpanded = true };
        for (int i = 0; i < 2_500; i++)
        {
            root.AddChild("n" + i.ToString(CultureInfo.InvariantCulture), "Node " + i.ToString(CultureInfo.InvariantCulture));
        }

        var tree = new MacTreeView { RowHeight = 28f };
        tree.AddRoot(root);
        Assert.Equal(2_501, tree.VisibleRows.Count);

        RecordingCanvas canvas = LayoutAndRender(tree, 320f, 280f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.InRange(tree.LastRenderedRowCount, 1, 25);
        Assert.Contains(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Node 0");
        Assert.DoesNotContain(canvas.Records, r => r.Command == "DrawText" && r.Detail == "Node 2000");
    }

    // -------------------------------------------------------------------------
    // 3. MacTreeDataGrid: Multi-Column Sticky Header & Cell Rendering
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTreeDataGrid_RendersMultiColumnHeadersHierarchicalIndentationAndCellValues()
    {
        var grid = new MacTreeDataGrid
        {
            HeaderHeight = 32f,
            RowHeight = 28f,
            AlternatingRows = true,
            ShowIndentGuides = true
        }
            .AddColumn("name", "Name", width: 220f)
            .AddColumn("kind", "Kind", width: 120f)
            .AddColumn("size", "Size", width: 100f, MacTextAlignment.End);

        var folder = new MacTreeNode(
            "src",
            "Source",
            MacIconGlyph.Folder,
            columnValues: new Dictionary<string, string>
            {
                ["kind"] = "Folder",
                ["size"] = "--"
            });

        folder.AddChild(new MacTreeNode(
            "tree",
            "MacTreeView.cs",
            MacIconGlyph.Layers,
            columnValues: new Dictionary<string, string>
            {
                ["kind"] = "C# Source",
                ["size"] = "52 KB"
            }));

        grid.AddRoot(folder);
        Assert.Single(grid.VisibleRows);

        grid.Expand(folder);
        Assert.Equal(2, grid.VisibleRows.Count);
        grid.SelectNode(folder.Children[0]);

        RecordingCanvas lightCanvas = LayoutAndRender(grid, 480f, 240f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Equal(2, grid.LastRenderedRowCount);
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Name");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Kind");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Size");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Source");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "MacTreeView.cs");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "C# Source");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "52 KB");

        // Dark Classic theme maintains balanced SaveDepth == 0
        LayoutAndRender(grid, 480f, 240f, MacTheme.Dark(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 4. MacTreeSelect: MacPopupLayer Dropdown, Filtering & Node Selection
    // -------------------------------------------------------------------------

    [Fact]
    public void MacTreeSelect_OpensPopupLayerFiltersHierarchyAndCommitsSelection()
    {
        var asia = new MacTreeNode("asia", "Asia", MacIconGlyph.Folder);
        var japan = asia.AddChild("jp", "Japan", MacIconGlyph.Folder);
        var tokyo = japan.AddChild("tyo", "Tokyo", MacIconGlyph.Sparkles);

        var europe = new MacTreeNode("eu", "Europe", MacIconGlyph.Folder);
        europe.AddChild("fr", "France", MacIconGlyph.Folder);

        var treeSelect = new MacTreeSelect("Select region...")
        {
            ShowSearch = true,
            ShowFullPath = true
        };
        treeSelect.AddRoot(asia).AddRoot(europe);

        var selectedHistory = new List<MacTreeNode?>();
        var openHistory = new List<bool>();
        treeSelect.SelectionChanged += n => selectedHistory.Add(n);
        treeSelect.OpenChanged += open => openHistory.Add(open);

        MacWindowRoot root = HostInWindow(treeSelect, 800f, 520f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        // Initial closed state renders placeholder
        RecordingCanvas closedCanvas = RenderRootBalanced(root);
        Assert.Contains(closedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Select region...");

        // Open frosted popup in MacPopupLayer
        treeSelect.OpenDropDown();
        Assert.True(treeSelect.IsOpen);
        Assert.True(root.PopupLayer.HasOpenPopups);

        RecordingCanvas openCanvas = RenderRootBalanced(root);
        Assert.True(openCanvas.HasCommand("DrawBackdropBlur"));
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Asia");
        Assert.Contains(openCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Europe");

        // Type into focused embedded MacSearchField to filter down to "Tokyo"
        MacElement? searchInput = root.FocusManager.FocusedElement;
        Assert.IsAssignableFrom<MacSearchField>(searchInput);
        searchInput!.OnTextInput(new MacTextInputEventArgs("Tokyo"));

        RecordingCanvas filteredCanvas = RenderRootBalanced(root);
        Assert.Contains(filteredCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Tokyo");
        Assert.DoesNotContain(filteredCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Europe");

        // Click "Tokyo" row inside the popup TreeView (skipping the SearchField text "Tokyo" above it)
        DrawRecord tokyoRecord = filteredCanvas.Records.Last(r => r.Command == "DrawText" && r.Detail == "Tokyo");
        MacElement? hit = root.HitTest(tokyoRecord.Bounds.Center);
        Assert.IsType<MacTreeView>(hit);
        hit!.OnPointerPressed(new MacPointerEventArgs(tokyoRecord.Bounds.Center, MacPointerButton.Left));

        Assert.Same(tokyo, treeSelect.SelectedNode);
        Assert.False(treeSelect.IsOpen);
        Assert.False(root.PopupLayer.HasOpenPopups);
        Assert.Single(selectedHistory);
        Assert.Equal(new[] { true, false }, openHistory);

        // Trigger pill now displays full hierarchical path "Asia / Japan / Tokyo"
        RecordingCanvas selectedCanvas = RenderRootBalanced(root);
        Assert.Contains(selectedCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Asia / Japan / Tokyo");

        // Dark LiquidGlass render stays balanced
        treeSelect.LocalTheme = MacTheme.Dark(MacVisualStyle.LiquidGlass);
        RenderRootBalanced(root);
    }

    // -------------------------------------------------------------------------
    // 5. MacVirtualListView: 100,000-Item Virtualization & ScrollToIndex
    // -------------------------------------------------------------------------

    [Fact]
    public void MacVirtualListView_100000Items_VirtualizesAndScrollsToIndexCleanly()
    {
        const int TotalItems = 100_000;
        var list = new MacVirtualListView
        {
            ItemCount = TotalItems,
            ItemHeight = 36f,
            AlternatingRows = true,
            TextProvider = i => "Entry #" + i.ToString(CultureInfo.InvariantCulture),
            SubtitleProvider = i => "Shard " + (i % 16).ToString(CultureInfo.InvariantCulture)
        };
        list.Selection.SelectionMode = MacSelectionMode.Multiple;

        var sw = Stopwatch.StartNew();
        RecordingCanvas topCanvas = LayoutAndRender(list, 420f, 360f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        sw.Stop();

        Assert.InRange(list.LastRenderedRowCount, 1, 25);
        Assert.True(sw.ElapsedMilliseconds < 200);
        Assert.Contains(topCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Entry #0");
        Assert.DoesNotContain(topCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Entry #75000");

        // Jump straight to index 75,000 via ScrollToIndex
        list.ScrollToIndex(75_000);
        Assert.True(list.ScrollOffsetY > 2_000_000f);

        RecordingCanvas deepCanvas = LayoutAndRender(list, 420f, 360f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.InRange(list.LastRenderedRowCount, 1, 25);
        Assert.Contains(deepCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Entry #75000");
        Assert.DoesNotContain(deepCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Entry #0");

        // Keyboard selection & activation
        int activated = -1;
        list.ItemActivated += idx => activated = idx;
        list.Selection.Select(75_000);
        list.OnKeyDown(new MacKeyEventArgs(MacKey.Down));
        Assert.Equal(75_001, list.Selection.PrimaryIndex);
        list.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(75_001, activated);
    }
}
