using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using MacUI.Sharp.Abstractions;
using MacUI.Sharp.Binding;
using MacUI.Sharp.Controls;
using MacUI.Sharp.Core;
using MacUI.Sharp.Data;
using MacUI.Sharp.Facades;
using MacUI.Sharp.Graphics;
using MacUI.Sharp.Localization;
using MacUI.Sharp.Primitives;
using MacUI.Sharp.Skia;
using MacUI.Sharp.Text;
using MacUI.Sharp.Theme;
using SkiaSharp;
using Xunit;

namespace MacUI.Sharp.Tests.V08;

/// <summary>
/// Comprehensive 5-TFM (<c>net48;net8.0;net9.0;net10.0;net11.0</c>) xUnit v3 verification suite for
/// <c>V0.8-RC2</c> Enterprise DataGrid, TreeView &amp; Code/Text Editor completion:
/// <list type="bullet">
/// <item><description><see cref="MacDataGrid"/> enterprise suite: Left/Right frozen columns, Star/Auto/Fill sizing, Shift multi-column sort with identity-preserving selection, per-column filters, visibility menu, column drag-reorder, checkbox column, TSV/RFC 4180 CSV export, row context menu, draggable horizontal scrollbar, BeginEdit horizontal auto-scroll &amp; inline IME</description></item>
/// <item><description><see cref="MacTreeView"/> &amp; <see cref="MacTreeDataGrid"/>: multi-select, <see cref="MacTreeView.TryMoveNode"/> reparent &amp; <see cref="MacTreeNode.IsDescendantOf"/> cycle rejection, <see cref="MacTreeNode.LoadChildrenAsync"/> lazy expansion, F2 inline rename, horizontal scroll, recursive sorting &amp; ancestor-preserving filtering</description></item>
/// <item><description><see cref="MacCodeEditor"/> &amp; <see cref="MacTextArea"/>: horizontal scroll vs WordWrap, Ctrl+F/Ctrl+H Find &amp; Replace with atomic ReplaceAll undo, Shift+Tab unindent, tab-stop expansion &amp; stable <see cref="MacTextArea.CachedLayoutRebuildCount"/></description></item>
/// <item><description><see cref="MacTextField"/> password reveal, clear button &amp; rich <see cref="MacImeClauseSpan"/> rendering; <see cref="MacSingleLineEditCore"/> ZWJ grapheme/word/clipboard/undo/IME; <see cref="MacAutoCompleteBox"/>, <see cref="MacEditableComboBox"/>, <see cref="MacTagInput"/> &amp; <see cref="MacCommandPalette"/> editing + IME + <see cref="MacElement.GetImeCaretRect"/>; <see cref="MacForm"/> horizontal layout, SubmitOnEnter &amp; Reset</description></item>
/// </list>
/// </summary>
[Collection("MacConfigGlobal")]
public sealed class V08RC2EnterpriseGridTreeAndEditorTests : IDisposable
{
    private sealed class GridCheckItem
    {
        public GridCheckItem(string title, string notes, bool isActive)
        {
            Title = title;
            Notes = notes;
            IsActive = isActive;
        }

        public string Title { get; set; }
        public string Notes { get; set; }
        public bool IsActive { get; set; }
    }

    public V08RC2EnterpriseGridTreeAndEditorTests()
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
        MacMessage.Clear();
        MacNotification.Clear();
        MacUIContext.Clear();
        MacDispatcher.CancelAll();
        MacDispatcher.Unbind();
        MacConfig.DetachAllWindows();
        MacConfig.ResetDefaults();
        MacLocalization.Current.CurrentLanguage = MacLocalization.English;
    }

    private static MacWindowRoot HostInWindow(
        MacElement content,
        out InMemoryClipboard clipboard,
        float width = 640f,
        float height = 360f,
        MacTheme? theme = null)
    {
        clipboard = new InMemoryClipboard();
        var root = new MacWindowRoot(theme ?? MacTheme.Light(MacVisualStyle.LiquidGlass))
        {
            Clipboard = clipboard,
            Content = content
        };
        root.Measure(new MacSize(width, height));
        root.Arrange(new MacRect(0f, 0f, width, height));
        return root;
    }

    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 640f,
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

    private static RecordingCanvas RenderBalanced(MacElement element)
    {
        var canvas = new RecordingCanvas();
        element.Render(canvas);
        Assert.Equal(0, canvas.SaveDepth);
        return canvas;
    }

    private static DrawRecord FindDrawTextRecord(RecordingCanvas canvas, string text)
    {
        for (int i = 0; i < canvas.Records.Count; i++)
        {
            DrawRecord rec = canvas.Records[i];
            if (rec.Command == nameof(IMacCanvas.DrawText) && string.Equals(rec.Detail, text, StringComparison.Ordinal))
                return rec;
        }

        throw new InvalidOperationException("Expected DrawText record with text: " + text);
    }

    private static void ClickHeader(MacDataGrid grid, float x, float y, MacKeyModifiers modifiers = MacKeyModifiers.None)
    {
        var pt = new MacPoint(x, y);
        var press = new MacPointerEventArgs(pt, MacPointerButton.Left, modifiers);
        grid.OnPointerPressed(press);
        var release = new MacPointerEventArgs(pt, MacPointerButton.Left, modifiers);
        grid.OnPointerReleased(release);
    }

    // =========================================================================
    // 1. MacDataGrid Enterprise Suite (6 tests)
    // =========================================================================

    [Fact]
    public void MacDataGrid_FrozenLeftAndRightColumns_PinAtBoundsWhileScrollingAndWinHitTests()
    {
        var grid = new MacDataGrid
        {
            HeaderHeight = 32f,
            RowHeight = 30f
        };

        var leftCol = new MacDataGridColumn("Id", "ID", width: 100f)
        {
            FreezePosition = MacDataGridFreezePosition.Left,
            IsEditable = true
        };
        var mid1 = new MacDataGridColumn("M1", "Mid 1", width: 160f) { IsEditable = true };
        var mid2 = new MacDataGridColumn("M2", "Mid 2", width: 160f) { IsEditable = true };
        var mid3 = new MacDataGridColumn("M3", "Mid 3", width: 160f) { IsEditable = true };
        var mid4 = new MacDataGridColumn("M4", "Mid 4", width: 160f) { IsEditable = true };
        var rightCol = new MacDataGridColumn("Action", "Action", width: 110f)
        {
            FreezePosition = MacDataGridFreezePosition.Right,
            IsEditable = true
        };

        grid.AddColumn(leftCol)
            .AddColumn(mid1)
            .AddColumn(mid2)
            .AddColumn(mid3)
            .AddColumn(mid4)
            .AddColumn(rightCol);

        grid.AddItem(new MacDataGridRow(
            ("Id", "L-0"),
            ("M1", "M1-0"),
            ("M2", "M2-0"),
            ("M3", "M3-0"),
            ("M4", "M4-0"),
            ("Action", "R-0")));
        grid.AddItem(new MacDataGridRow(
            ("Id", "L-1"),
            ("M1", "M1-1"),
            ("M2", "M2-1"),
            ("M3", "M3-1"),
            ("M4", "M4-1"),
            ("Action", "R-1")));

        // Viewport width 520: Left [0..100], Center [100..410] (width 310), Right [410..520]
        // Total scrollable center = 640 -> MaxScrollOffsetX = 330.
        RecordingCanvas initialCanvas = LayoutAndRender(grid, 520f, 220f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(grid.MaxScrollOffsetX > 300f);

        DrawRecord leftBefore = FindDrawTextRecord(initialCanvas, "L-0");
        DrawRecord rightBefore = FindDrawTextRecord(initialCanvas, "R-0");
        Assert.InRange(leftBefore.Bounds.X, 0f, 100f);
        Assert.InRange(rightBefore.Bounds.X, 410f, 520f);

        // Scroll horizontally into the far right of the middle columns.
        grid.ScrollOffsetX = 280f;
        Assert.True(grid.ScrollOffsetX >= 279f);

        RecordingCanvas scrolledCanvas = RenderBalanced(grid);
        DrawRecord leftAfter = FindDrawTextRecord(scrolledCanvas, "L-0");
        DrawRecord rightAfter = FindDrawTextRecord(scrolledCanvas, "R-0");
        DrawRecord mid4After = FindDrawTextRecord(scrolledCanvas, "M4-0");

        // Left and Right frozen columns remain strictly pinned at identical X bounds.
        Assert.Equal(leftBefore.Bounds.X, leftAfter.Bounds.X, precision: 2);
        Assert.Equal(rightBefore.Bounds.X, rightAfter.Bounds.X, precision: 2);
        Assert.InRange(mid4After.Bounds.X, 100f, 410f);

        // Hit-test priority: double-clicking inside frozen Left [0..100] edits "Id" (never scrolled middle cells).
        var leftDbl = new MacPointerEventArgs(new MacPoint(50f, 32f + 15f), MacPointerButton.Left, clickCount: 2);
        grid.OnPointerPressed(leftDbl);
        Assert.True(leftDbl.Handled);
        Assert.True(grid.IsEditing);
        Assert.Equal("Id", grid.EditingColumnKey);
        Assert.Equal("L-0", grid.EditingText);
        grid.CancelEdit();

        // Hit-test priority: double-clicking inside frozen Right [410..520] edits "Action" (wins over scrolled middle cells).
        var rightDbl = new MacPointerEventArgs(new MacPoint(465f, 32f + 15f), MacPointerButton.Left, clickCount: 2);
        grid.OnPointerPressed(rightDbl);
        Assert.True(rightDbl.Handled);
        Assert.True(grid.IsEditing);
        Assert.Equal("Action", grid.EditingColumnKey);
        Assert.Equal("R-0", grid.EditingText);
        grid.CancelEdit();
    }

    [Fact]
    public void MacDataGrid_StarAutoFillWidthDistribution_RespectsMinMaxAndUpdatesActualWidth()
    {
        var fixedCol = new MacDataGridColumn("Fixed", "Fixed", width: 100f)
        {
            WidthMode = MacDataGridColumnWidthMode.Pixel
        };
        var autoCol = new MacDataGridColumn("Auto", "Auto Header", width: 140f)
        {
            WidthMode = MacDataGridColumnWidthMode.Auto,
            MinWidth = 60f,
            MaxWidth = 180f
        };
        var starCapped = new MacDataGridColumn("StarCap", "Capped", width: 100f)
        {
            WidthMode = MacDataGridColumnWidthMode.Star,
            StarWeight = 1f,
            MinWidth = 90f,
            MaxWidth = 120f
        };
        var starWide = new MacDataGridColumn("StarWide", "Wide", width: 100f)
        {
            WidthMode = MacDataGridColumnWidthMode.Star,
            StarWeight = 2f,
            MinWidth = 80f,
            MaxWidth = 600f
        };
        var fillCol = new MacDataGridColumn("Fill", "Fill", width: 100f)
        {
            WidthMode = MacDataGridColumnWidthMode.Fill,
            StarWeight = 1f,
            MinWidth = 80f,
            MaxWidth = 600f
        };
        var hiddenCol = new MacDataGridColumn("Hidden", "Hidden", width: 150f)
        {
            IsVisible = false
        };

        var grid = new MacDataGrid();
        grid.AddColumn(fixedCol)
            .AddColumn(autoCol)
            .AddColumn(starCapped)
            .AddColumn(starWide)
            .AddColumn(fillCol)
            .AddColumn(hiddenCol);

        grid.AddItem(new MacDataGridRow(
            ("Fixed", "F1"),
            ("Auto", "MeasuredAutoContentValue"),
            ("StarCap", "S1"),
            ("StarWide", "S2"),
            ("Fill", "FillValue"),
            ("Hidden", "H1")));

        // Wide viewport (800px): starCapped hits MaxWidth=120 and excess redistributes 2:1 to starWide & fillCol.
        LayoutAndRender(grid, 800f, 220f, MacTheme.Light(MacVisualStyle.Classic));

        Assert.Equal(100f, fixedCol.ActualWidth, precision: 2);
        Assert.InRange(autoCol.ActualWidth, 60f, 180f);
        Assert.Equal(120f, starCapped.ActualWidth, precision: 2);
        Assert.Equal(0f, hiddenCol.ActualWidth, precision: 2);

        float remainingAfterCap = 800f - fixedCol.ActualWidth - autoCol.ActualWidth - starCapped.ActualWidth;
        float expectedStarWide = remainingAfterCap * (2f / 3f);
        float expectedFill = remainingAfterCap * (1f / 3f);
        Assert.InRange(starWide.ActualWidth, expectedStarWide - 1f, expectedStarWide + 1f);
        Assert.InRange(fillCol.ActualWidth, expectedFill - 1f, expectedFill + 1f);

        float sumWide = fixedCol.ActualWidth + autoCol.ActualWidth + starCapped.ActualWidth + starWide.ActualWidth + fillCol.ActualWidth;
        Assert.InRange(sumWide, 799f, 801f);

        // Narrow viewport (380px): Star and Fill columns strictly honor MinWidth bounds.
        LayoutAndRender(grid, 380f, 220f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(starCapped.ActualWidth >= 90f);
        Assert.True(starWide.ActualWidth >= 80f);
        Assert.True(fillCol.ActualWidth >= 80f);
        Assert.InRange(autoCol.ActualWidth, 60f, 180f);
    }

    [Fact]
    public void MacDataGrid_ShiftMultiColumnSortAndIdentityPreservingSelection_AcrossSortAndFilter()
    {
        var deptCol = new MacDataGridColumn("Dept", "Dept", width: 140f);
        var scoreCol = new MacDataGridColumn("Score", "Score", width: 140f, MacTextAlignment.End);
        var nameCol = new MacDataGridColumn("Name", "Name", width: 160f);

        var grid = new MacDataGrid
        {
            HeaderHeight = 32f,
            RowHeight = 28f
        };
        grid.AddColumn(deptCol).AddColumn(scoreCol).AddColumn(nameCol);

        var r0 = new MacDataGridRow(("Dept", "Engineering"), ("Score", 80), ("Name", "Zara"));
        var r1 = new MacDataGridRow(("Dept", "Design"), ("Score", 95), ("Name", "Alice"));
        var r2 = new MacDataGridRow(("Dept", "Engineering"), ("Score", 95), ("Name", "Bob"));
        var r3 = new MacDataGridRow(("Dept", "Design"), ("Score", 70), ("Name", "Carol"));
        var r4 = new MacDataGridRow(("Dept", "Engineering"), ("Score", 90), ("Name", "Aaron"));
        grid.SetItems(new object[] { r0, r1, r2, r3, r4 });

        // Select r0 (index 0) and r1 (index 1, primary).
        grid.Selection.Select(0);
        grid.Selection.Toggle(1);
        Assert.Equal(2, grid.Selection.SelectedCount);
        Assert.Equal(1, grid.Selection.PrimaryIndex);

        LayoutAndRender(grid, 500f, 260f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        // 1. Click Dept header -> Dept ASC
        ClickHeader(grid, 70f, 16f);
        Assert.Single(grid.SortDescriptors);
        Assert.Same(deptCol, grid.SortDescriptors[0].Column);
        Assert.True(grid.SortDescriptors[0].Ascending);

        // 2. Shift+Click Score header -> secondary sort Score ASC
        ClickHeader(grid, 210f, 16f, MacKeyModifiers.Shift);
        Assert.Equal(2, grid.SortDescriptors.Count);
        Assert.Equal(0, grid.SortDescriptors[0].OrderIndex);
        Assert.Equal(1, grid.SortDescriptors[1].OrderIndex);
        Assert.Same(scoreCol, grid.SortDescriptors[1].Column);
        Assert.True(grid.SortDescriptors[1].Ascending);

        // 3. Shift+Click Score header again -> toggles Score to DESC while preserving Dept ASC
        ClickHeader(grid, 210f, 16f, MacKeyModifiers.Shift);
        Assert.Equal(2, grid.SortDescriptors.Count);
        Assert.True(grid.SortDescriptors[0].Ascending);
        Assert.False(grid.SortDescriptors[1].Ascending);

        // Render and verify multi-column sort order badges "1" and "2" are drawn inside header bounds.
        RecordingCanvas sortedCanvas = RenderBalanced(grid);
        Assert.Contains(sortedCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "1" && r.Bounds.Y < grid.HeaderHeight);
        Assert.Contains(sortedCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "2" && r.Bounds.Y < grid.HeaderHeight);

        // Expected multi-sort order: Design (95 r1, 70 r3), Engineering (95 r2, 90 r4, 80 r0).
        Assert.Same(r1, grid.ViewItems[0]);
        Assert.Same(r3, grid.ViewItems[1]);
        Assert.Same(r2, grid.ViewItems[2]);
        Assert.Same(r4, grid.ViewItems[3]);
        Assert.Same(r0, grid.ViewItems[4]);

        // Item-identity-preserving selection after multi-sort: r1 moved 1->0 (primary) and r0 moved 0->4!
        Assert.Equal(2, grid.Selection.SelectedCount);
        Assert.True(grid.Selection.IsSelected(0));
        Assert.True(grid.Selection.IsSelected(4));
        Assert.Equal(0, grid.Selection.PrimaryIndex);

        // Item-identity-preserving selection after filter: "Engineering" hides r1; r0 moves 4->2 and stays selected!
        grid.SetFilter("Engineering");
        Assert.Equal(3, grid.ViewItems.Count);
        Assert.Same(r2, grid.ViewItems[0]);
        Assert.Same(r4, grid.ViewItems[1]);
        Assert.Same(r0, grid.ViewItems[2]);
        Assert.Single(grid.Selection.SelectedIndices);
        Assert.True(grid.Selection.IsSelected(2));

        // Clearing filter preserves r0's selection at its restored index (4).
        grid.SetFilter(null);
        Assert.Equal(5, grid.ViewItems.Count);
        Assert.Single(grid.Selection.SelectedIndices);
        Assert.True(grid.Selection.IsSelected(4));
        Assert.Same(r0, grid.ViewItems[4]);
    }

    [Fact]
    public void MacDataGrid_PerColumnFilteringVisibilityMenuAndDragReorder_UpdateViewAndDisplayIndex()
    {
        var nameCol = new MacDataGridColumn("Name", "Name", width: 120f);
        var cityCol = new MacDataGridColumn("City", "City", width: 120f);
        var ageCol = new MacDataGridColumn("Age", "Age", width: 120f);

        var grid = new MacDataGrid
        {
            HeaderHeight = 32f,
            AllowColumnReorder = true
        };
        grid.AddColumn(nameCol).AddColumn(cityCol).AddColumn(ageCol);

        grid.SetItems(new object[]
        {
            new MacDataGridRow(("Name", "Alice"), ("City", "Tokyo"), ("Age", 32)),
            new MacDataGridRow(("Name", "Bob"), ("City", "Paris"), ("Age", 24)),
            new MacDataGridRow(("Name", "Clara"), ("City", "Tokyo"), ("Age", 41)),
            new MacDataGridRow(("Name", "Dan"), ("City", "London"), ("Age", 29))
        });

        // 1. Per-column text filter + FilterPredicate composition
        grid.SetColumnFilter(cityCol, "tokyo");
        Assert.Equal(2, grid.ViewItems.Count);

        ageCol.FilterPredicate = o => o is MacDataGridRow row && row["Age"] is int age && age >= 35;
        MacDataGridRow filteredRow = Assert.IsType<MacDataGridRow>(Assert.Single(grid.ViewItems));
        Assert.Equal("Clara", filteredRow.GetText("Name"));

        RecordingCanvas filteredCanvas = LayoutAndRender(grid, 420f, 220f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(filteredCanvas.HasCommand(nameof(IMacCanvas.DrawPath))); // filter funnel glyph

        grid.ClearColumnFilters();
        Assert.Null(cityCol.FilterText);
        Assert.Null(ageCol.FilterPredicate);
        Assert.Equal(4, grid.ViewItems.Count);

        // 2. Column visibility toggle via BuildColumnVisibilityMenu
        MacContextMenu visMenu = grid.BuildColumnVisibilityMenu();
        Assert.Equal(3, visMenu.Items.Count);
        Assert.All(visMenu.Items, item => Assert.True(item.IsChecked));

        visMenu.Items[1].Execute(); // hide City
        Assert.False(cityCol.IsVisible);
        Assert.Equal(2, grid.VisibleColumns.Count);
        Assert.DoesNotContain(cityCol, grid.VisibleColumns);

        MacContextMenu visMenu2 = grid.BuildColumnVisibilityMenu();
        Assert.False(visMenu2.Items[1].IsChecked);
        visMenu2.Items[1].Execute(); // restore City
        Assert.True(cityCol.IsVisible);
        Assert.Equal(3, grid.VisibleColumns.Count);

        // 3. Interactive header drag-reorder updates DisplayIndex and fires ColumnReordered
        var reorderEvents = new List<(MacDataGridColumn Col, int OldIdx, int NewIdx)>();
        grid.ColumnReordered += (c, oldIdx, newIdx) => reorderEvents.Add((c, oldIdx, newIdx));

        LayoutAndRender(grid, 420f, 220f, MacTheme.Light(MacVisualStyle.Classic));

        // Drag Name column [0..120] past Age column [240..360] -> moves from index 0 to index 2.
        grid.OnPointerPressed(new MacPointerEventArgs(new MacPoint(60f, 16f), MacPointerButton.Left));
        grid.OnPointerMoved(new MacPointerEventArgs(new MacPoint(180f, 16f), MacPointerButton.Left));
        grid.OnPointerMoved(new MacPointerEventArgs(new MacPoint(345f, 16f), MacPointerButton.Left));
        RenderBalanced(grid); // renders live column drag ghost & drop bar cleanly
        grid.OnPointerReleased(new MacPointerEventArgs(new MacPoint(345f, 16f), MacPointerButton.Left));

        var reordered = Assert.Single(reorderEvents);
        Assert.Same(nameCol, reordered.Col);
        Assert.Equal(0, reordered.OldIdx);
        Assert.Equal(2, reordered.NewIdx);
        Assert.Same(cityCol, grid.VisibleColumns[0]);
        Assert.Same(ageCol, grid.VisibleColumns[1]);
        Assert.Same(nameCol, grid.VisibleColumns[2]);
        Assert.Equal(0, cityCol.DisplayIndex);
        Assert.Equal(1, ageCol.DisplayIndex);
        Assert.Equal(2, nameCol.DisplayIndex);
    }

    [Fact]
    public void MacDataGrid_CheckBoxColumnToggle_TsvCsvRfc4180Export_AndRowContextMenuRequested()
    {
        var item0 = new GridCheckItem("Alpha", "Plain note", isActive: false);
        var item1 = new GridCheckItem("Beta, \"Pro\"", "Line1\nLine2", isActive: true);

        var activeCol = new MacDataGridColumn("Active", "Active", width: 80f)
        {
            IsCheckBoxColumn = true,
            CheckStateSelector = o => ((GridCheckItem)o).IsActive,
            CheckStateSetter = (o, v) => ((GridCheckItem)o).IsActive = v
        };
        var titleCol = new MacDataGridColumn("Title", "Title", width: 160f)
        {
            ValueSelector = o => ((GridCheckItem)o).Title
        };
        var notesCol = new MacDataGridColumn("Notes", "Notes", width: 220f)
        {
            ValueSelector = o => ((GridCheckItem)o).Notes
        };

        var rowMenu = new MacContextMenu();
        rowMenu.AddItem("Inspect Row");

        var grid = new MacDataGrid
        {
            HeaderHeight = 32f,
            RowHeight = 30f,
            RowContextMenu = rowMenu
        };
        grid.AddColumn(activeCol).AddColumn(titleCol).AddColumn(notesCol);
        grid.SetItems(new object[] { item0, item1 });

        var editedEvents = new List<(int Row, string Key, string Value)>();
        grid.CellEdited += (r, k, v) => editedEvents.Add((r, k, v));

        var contextEvents = new List<(int Row, object Item, MacPoint Pos)>();
        grid.RowContextMenuRequested += (r, item, pos) => contextEvents.Add((r, item, pos));

        HostInWindow(grid, out InMemoryClipboard clipboard, 500f, 220f);
        RenderBalanced(grid);

        // 1. Click checkbox cell on row 0 -> toggles false -> true and fires CellEdited
        var checkPos = new MacPoint(grid.Bounds.X + 40f, grid.Bounds.Y + 32f + 15f);
        var checkClick = new MacPointerEventArgs(checkPos, MacPointerButton.Left);
        grid.OnPointerPressed(checkClick);
        Assert.True(checkClick.Handled);
        Assert.True(item0.IsActive);
        Assert.Single(editedEvents);
        Assert.Equal((0, "Active", bool.TrueString), editedEvents[0]);

        // Second click toggles back true -> false
        grid.OnPointerPressed(new MacPointerEventArgs(checkPos, MacPointerButton.Left));
        Assert.False(item0.IsActive);

        // 2. TSV copy & RFC 4180 CSV export across selected rows
        grid.Selection.Select(0);
        grid.Selection.Toggle(1);

        string tsv = grid.CopySelectionAsTsv(includeHeaders: true);
        Assert.Equal(tsv, clipboard.GetText());
        string[] tsvLines = tsv.Split('\n');
        Assert.Equal(3, tsvLines.Length);
        Assert.Equal("Active\tTitle\tNotes", tsvLines[0]);
        Assert.Equal("False\tAlpha\tPlain note", tsvLines[1]);
        Assert.Equal("True\tBeta, \"Pro\"\tLine1 Line2", tsvLines[2]);

        string csv = grid.ExportSelectionAsCsv(includeHeaders: true);
        Assert.StartsWith("Active,Title,Notes\nFalse,Alpha,Plain note\n", csv, StringComparison.Ordinal);
        Assert.Contains("\"Beta, \"\"Pro\"\"\"", csv, StringComparison.Ordinal);
        Assert.Contains("\"Line1\nLine2\"", csv, StringComparison.Ordinal);

        // 3. Right-click on row 1 raises RowContextMenuRequested and opens RowContextMenu
        var rightClickPos = new MacPoint(grid.Bounds.X + 150f, grid.Bounds.Y + 32f + 30f + 15f);
        var rightClick = new MacPointerEventArgs(rightClickPos, MacPointerButton.Right);
        grid.OnPointerPressed(rightClick);
        Assert.True(rightClick.Handled);
        var ctx = Assert.Single(contextEvents);
        Assert.Equal(1, ctx.Row);
        Assert.Same(item1, ctx.Item);
        Assert.Equal(rightClickPos, ctx.Pos);
        Assert.True(rowMenu.IsOpen);
    }

    [Fact]
    public void MacDataGrid_DraggableHorizontalScrollBar_BeginEditAutoScroll_AndInlineIme()
    {
        var grid = new MacDataGrid
        {
            HeaderHeight = 32f,
            RowHeight = 30f
        };

        for (int i = 0; i < 5; i++)
        {
            grid.AddColumn(new MacDataGridColumn("C" + i.ToString(CultureInfo.InvariantCulture), "Col " + i.ToString(CultureInfo.InvariantCulture), width: 150f)
            {
                IsEditable = true
            });
        }

        var row0 = new MacDataGridRow(("C0", "V0"), ("C1", "V1"), ("C2", "V2"), ("C3", "V3"), ("C4", "Far"));
        var row1 = new MacDataGridRow(("C0", "W0"), ("C1", "W1"), ("C2", "W2"), ("C3", "W3"), ("C4", "End"));
        grid.SetItems(new object[] { row0, row1 });

        MacWindowRoot root = HostInWindow(grid, out _, 360f, 220f);
        root.FocusManager.SetFocus(grid);
        RenderBalanced(grid);

        Assert.True(grid.MaxScrollOffsetX > 350f);

        // 1. Drag horizontal scrollbar thumb along the bottom 12px hit strip (y = 214)
        var pressThumb = new MacPointerEventArgs(new MacPoint(40f, 214f), MacPointerButton.Left);
        grid.OnPointerPressed(pressThumb);
        Assert.True(pressThumb.Handled);

        var dragThumb = new MacPointerEventArgs(new MacPoint(220f, 214f), MacPointerButton.Left);
        grid.OnPointerMoved(dragThumb);
        Assert.True(dragThumb.Handled);
        Assert.True(grid.ScrollOffsetX > 150f);

        var releaseThumb = new MacPointerEventArgs(new MacPoint(220f, 214f), MacPointerButton.Left);
        grid.OnPointerReleased(releaseThumb);
        Assert.True(releaseThumb.Handled);

        // 2. BeginEdit on off-screen column C4 automatically scrolls horizontally into view
        grid.ScrollOffsetX = 0f;
        Assert.Equal(0f, grid.ScrollOffsetX, precision: 2);

        grid.BeginEdit(0, "C4");
        Assert.True(grid.IsEditing);
        Assert.Equal("C4", grid.EditingColumnKey);
        Assert.True(grid.ScrollOffsetX > 300f);

        // 3. Inline IME composition inside active cell editor + caret rect
        Assert.True(grid.SupportsInlineImeComposition);
        Assert.True(grid.GetImeCaretRect().HasValue);

        var preeditArgs = new MacImeCompositionEventArgs("にほん", cursorIndex: 3, isActive: true, isCommitted: false);
        grid.OnImeComposition(preeditArgs);
        Assert.True(preeditArgs.Handled);
        Assert.True(grid.IsImeComposing);
        Assert.Equal("にほん", grid.ImeCompositionText);

        RecordingCanvas imeCanvas = RenderBalanced(grid);
        Assert.Contains(imeCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail != null && r.Detail.IndexOf("にほん", StringComparison.Ordinal) >= 0);

        var commitArgs = new MacImeCompositionEventArgs("日本", cursorIndex: 2, isActive: false, isCommitted: true);
        grid.OnImeComposition(commitArgs);
        Assert.True(commitArgs.Handled);
        Assert.False(grid.IsImeComposing);
        Assert.Equal("Far日本", grid.EditingText);

        grid.CommitEdit();
        Assert.False(grid.IsEditing);
        Assert.Equal("Far日本", row0.GetText("C4"));
    }

    // =========================================================================
    // 2. MacTreeView & MacTreeDataGrid Suite (5 tests)
    // =========================================================================

    [Fact]
    public void MacTreeView_MultiSelect_CtrlClickShiftRangeAndCtrlA()
    {
        var rootNode = new MacTreeNode("root", "Workspace") { IsExpanded = true };
        var n0 = rootNode.AddChild("n0", "Alpha");
        var n1 = rootNode.AddChild("n1", "Beta");
        var n2 = rootNode.AddChild("n2", "Gamma");
        var n3 = rootNode.AddChild("n3", "Delta");
        var n4 = rootNode.AddChild("n4", "Epsilon");

        var tree = new MacTreeView
        {
            SelectionMode = MacSelectionMode.Multiple,
            RowHeight = 28f
        };
        tree.AddRoot(rootNode);

        int multiSelectionEvents = 0;
        tree.SelectedNodesChanged += _ => multiSelectionEvents++;

        LayoutAndRender(tree, 320f, 240f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Equal(6, tree.VisibleRows.Count);

        float RowCenterY(int rowIdx) => 4f + rowIdx * 28f + 14f;

        // Click row 1 (n0)
        tree.OnPointerPressed(new MacPointerEventArgs(new MacPoint(140f, RowCenterY(1)), MacPointerButton.Left));
        Assert.Same(n0, Assert.Single(tree.SelectedNodes));
        Assert.Same(n0, tree.SelectedNode);

        // Ctrl+Click row 4 (n3) -> {n0, n3}
        tree.OnPointerPressed(new MacPointerEventArgs(new MacPoint(140f, RowCenterY(4)), MacPointerButton.Left, MacKeyModifiers.Control));
        Assert.Equal(2, tree.SelectedNodes.Count);
        Assert.True(tree.IsNodeSelected(n0));
        Assert.True(tree.IsNodeSelected(n3));

        // Ctrl+Click row 1 (n0) toggles it off -> {n3}
        tree.OnPointerPressed(new MacPointerEventArgs(new MacPoint(140f, RowCenterY(1)), MacPointerButton.Left, MacKeyModifiers.Control));
        Assert.Same(n3, Assert.Single(tree.SelectedNodes));

        // Shift+Click row 2 (n1) from anchor n3 (row 4) -> selects range {n1, n2, n3}
        tree.OnPointerPressed(new MacPointerEventArgs(new MacPoint(140f, RowCenterY(2)), MacPointerButton.Left, MacKeyModifiers.Shift));
        Assert.Equal(3, tree.SelectedNodes.Count);
        Assert.True(tree.IsNodeSelected(n1));
        Assert.True(tree.IsNodeSelected(n2));
        Assert.True(tree.IsNodeSelected(n3));
        Assert.False(tree.IsNodeSelected(n0));
        Assert.False(tree.IsNodeSelected(n4));

        // Ctrl+A selects all 6 visible nodes
        var ctrlA = new MacKeyEventArgs(MacKey.A, MacKeyModifiers.Control);
        tree.OnKeyDown(ctrlA);
        Assert.True(ctrlA.Handled);
        Assert.Equal(6, tree.SelectedNodes.Count);
        Assert.True(tree.IsNodeSelected(rootNode));
        Assert.True(tree.IsNodeSelected(n4));
        Assert.True(multiSelectionEvents >= 5);
    }

    [Fact]
    public void MacTreeView_TryMoveNodeReparentAndDragReorder_RejectsCyclesViaIsDescendantOf()
    {
        var folderA = new MacTreeNode("a", "Folder A", MacIconGlyph.Folder) { IsExpanded = true };
        var subA = folderA.AddChild("sa", "Sub A", MacIconGlyph.Folder);
        subA.IsExpanded = true;
        var leafA = subA.AddChild("la", "Leaf A");

        var folderB = new MacTreeNode("b", "Folder B", MacIconGlyph.Folder) { IsExpanded = true };
        var leafB = folderB.AddChild("lb", "Leaf B");

        Assert.True(leafA.IsDescendantOf(folderA));
        Assert.True(folderA.IsDescendantOf(folderA));
        Assert.False(folderA.IsDescendantOf(leafA));
        Assert.False(leafB.IsDescendantOf(folderA));

        var tree = new MacTreeView
        {
            AllowDragReorder = true,
            RowHeight = 28f
        };
        tree.AddRoot(folderA).AddRoot(folderB);

        var movedEvents = new List<(MacTreeNode Node, MacTreeNode? NewParent, int Index)>();
        tree.NodeMoved += (n, p, i) => movedEvents.Add((n, p, i));

        // Cycle protection: cannot move an ancestor into itself or any of its descendants.
        Assert.False(tree.TryMoveNode(folderA, folderA, 0));
        Assert.False(tree.TryMoveNode(folderA, subA, 0));
        Assert.False(tree.TryMoveNode(folderA, leafA, 0));

        // CanDrop = false guard
        folderB.CanDrop = false;
        Assert.False(tree.TryMoveNode(leafA, folderB, 0));
        folderB.CanDrop = true;
        Assert.Empty(movedEvents);

        // Valid programmatic reparent: leafA moves from subA into folderB at index 0
        Assert.True(tree.TryMoveNode(leafA, folderB, 0));
        Assert.Same(folderB, leafA.Parent);
        Assert.Same(leafA, folderB.Children[0]);
        Assert.Empty(subA.Children);
        Assert.Single(movedEvents);
        Assert.Equal((leafA, folderB, 0), movedEvents[0]);

        // Valid promotion to root level (newParent == null)
        Assert.True(tree.TryMoveNode(leafA, null, 0));
        Assert.Null(leafA.Parent);
        Assert.Same(leafA, tree.Roots[0]);

        // Interactive pointer drag-reparent: drag leafB onto center of folderA (Inside drop zone)
        LayoutAndRender(tree, 320f, 260f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        int leafBRow = -1;
        int folderARow = -1;
        for (int i = 0; i < tree.VisibleRows.Count; i++)
        {
            if (ReferenceEquals(tree.VisibleRows[i].Node, leafB))
                leafBRow = i;
            if (ReferenceEquals(tree.VisibleRows[i].Node, folderA))
                folderARow = i;
        }
        Assert.True(leafBRow >= 0 && folderARow >= 0);

        float leafBY = 4f + leafBRow * 28f + 14f;
        float folderAY = 4f + folderARow * 28f + 14f;

        tree.OnPointerPressed(new MacPointerEventArgs(new MacPoint(140f, leafBY), MacPointerButton.Left));
        tree.OnPointerMoved(new MacPointerEventArgs(new MacPoint(140f, folderAY), MacPointerButton.Left));
        RenderBalanced(tree); // draws drag target highlight cleanly
        tree.OnPointerReleased(new MacPointerEventArgs(new MacPoint(140f, folderAY), MacPointerButton.Left));

        Assert.Same(folderA, leafB.Parent);
        Assert.Contains(leafB, folderA.Children);
    }

    [Fact]
    public async Task MacTreeNode_AndMacTreeView_LoadChildrenAsync_LazilyMaterializesUnrealizedChildren()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;

        var tcs = new TaskCompletionSource<IReadOnlyList<MacTreeNode>>(TaskCreationOptions.RunContinuationsAsynchronously);
        int loaderCalls = 0;

        var lazyNode = new MacTreeNode("remote", "Remote Bucket", MacIconGlyph.Folder)
        {
            HasUnrealizedChildren = true,
            ChildrenLoader = (_, _) =>
            {
                loaderCalls++;
                return tcs.Task;
            }
        };

        Assert.True(lazyNode.HasUnrealizedChildren);
        Assert.False(lazyNode.HasChildren);

        // Concurrent duplicate invocations are guarded while IsLoadingChildren is true.
        Task<bool> firstLoad = lazyNode.LoadChildrenAsync(ct);
        Assert.True(lazyNode.IsLoadingChildren);

        bool duplicateResult = await lazyNode.LoadChildrenAsync(ct);
        Assert.False(duplicateResult);
        Assert.Equal(1, loaderCalls);

        var child1 = new MacTreeNode("c1", "logs.parquet");
        var child2 = new MacTreeNode("c2", "metrics.parquet");
        tcs.SetResult(new[] { child1, child2 });

        bool firstResult = await firstLoad;
        Assert.True(firstResult);
        Assert.False(lazyNode.IsLoadingChildren);
        Assert.False(lazyNode.HasUnrealizedChildren);
        Assert.Equal(2, lazyNode.Children.Count);
        Assert.Same(lazyNode, child1.Parent);
        Assert.Same(lazyNode, child2.Parent);

        // MacTreeView.Expand automatically invokes ChildrenLoader on HasUnrealizedChildren branches.
        var syncLazyBranch = new MacTreeNode("db", "Database", MacIconGlyph.Folder)
        {
            HasUnrealizedChildren = true,
            ChildrenLoader = (_, _) => Task.FromResult<IReadOnlyList<MacTreeNode>>(new[]
            {
                new MacTreeNode("tbl1", "Users"),
                new MacTreeNode("tbl2", "Orders")
            })
        };

        var tree = new MacTreeView { RowHeight = 28f };
        tree.AddRoot(syncLazyBranch);

        // Collapsed unrealized branch still displays its disclosure chevron path.
        RecordingCanvas collapsedCanvas = LayoutAndRender(tree, 280f, 180f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(collapsedCanvas.HasCommand(nameof(IMacCanvas.DrawPath)));
        Assert.Single(tree.VisibleRows);

        tree.Expand(syncLazyBranch);
        Assert.False(syncLazyBranch.HasUnrealizedChildren);
        Assert.Equal(2, syncLazyBranch.Children.Count);
        Assert.Equal(3, tree.VisibleRows.Count);
        Assert.Equal("Users", tree.VisibleRows[1].Node.Label);
        Assert.Equal("Orders", tree.VisibleRows[2].Node.Label);
    }

    [Fact]
    public void MacTreeView_F2InlineRenameAndHorizontalScrollOffsetX()
    {
        const string LongName = "EnterpriseDistributedStorageEngineServiceModule_VeryLongDirectoryName_2026";
        var rootNode = new MacTreeNode("root", "Root", MacIconGlyph.Folder) { IsExpanded = true };
        var deep = rootNode.AddChild("sub", "Subfolder", MacIconGlyph.Folder);
        deep.IsExpanded = true;
        var target = deep.AddChild("svc", LongName);

        var tree = new MacTreeView
        {
            RowHeight = 28f,
            AllowInlineRename = true
        };
        tree.AddRoot(rootNode);

        MacWindowRoot windowRoot = HostInWindow(tree, out _, 200f, 180f);
        windowRoot.FocusManager.SetFocus(tree);
        RenderBalanced(tree);

        // 1. Horizontal scrolling via ScrollOffsetX and mouse wheel (DeltaX & Shift+DeltaY)
        Assert.True(tree.MaxScrollOffsetX > 40f);

        var wheelX = new MacScrollEventArgs(new MacPoint(100f, 60f), deltaX: -2f, deltaY: 0f);
        tree.OnScrollWheel(wheelX);
        Assert.True(wheelX.Handled);
        Assert.True(tree.ScrollOffsetX > 0f);

        float afterDeltaX = tree.ScrollOffsetX;
        var shiftWheel = new MacScrollEventArgs(new MacPoint(100f, 60f), deltaX: 0f, deltaY: -1f, MacKeyModifiers.Shift);
        tree.OnScrollWheel(shiftWheel);
        Assert.True(shiftWheel.Handled);
        Assert.True(tree.ScrollOffsetX >= afterDeltaX);

        tree.ScrollOffsetX = 99999f;
        Assert.Equal(tree.MaxScrollOffsetX, tree.ScrollOffsetX, precision: 2);

        // 2. F2 inline rename -> text input -> CommitRename -> NodeRenamed
        var renamedEvents = new List<(MacTreeNode Node, string OldLabel, string NewLabel)>();
        tree.NodeRenamed += (n, oldL, newL) => renamedEvents.Add((n, oldL, newL));

        tree.SelectNode(target);
        var f2 = new MacKeyEventArgs(MacKey.F2);
        tree.OnKeyDown(f2);
        Assert.True(f2.Handled);
        Assert.Same(target, tree.RenamingNode);
        Assert.True(tree.IsAcceptingTextInput);
        Assert.Equal(LongName, tree.RenameDraftText);

        // Render while rename box is open so caret rect is populated
        RenderBalanced(tree);
        Assert.True(tree.GetImeCaretRect().HasValue);

        // Select all inside inline rename box, type new label, commit via Enter
        tree.OnKeyDown(new MacKeyEventArgs(MacKey.A, MacKeyModifiers.Control));
        var typed = new MacTextInputEventArgs("StorageService");
        tree.OnTextInput(typed);
        Assert.True(typed.Handled);
        Assert.Equal("StorageService", tree.RenameDraftText);

        Assert.True(tree.CommitRename());
        Assert.Null(tree.RenamingNode);
        Assert.Equal("StorageService", target.Label);
        var renameEv = Assert.Single(renamedEvents);
        Assert.Same(target, renameEv.Node);
        Assert.Equal(LongName, renameEv.OldLabel);
        Assert.Equal("StorageService", renameEv.NewLabel);

        // 3. BeginRename -> edit -> CancelRename reverts without firing NodeRenamed
        Assert.True(tree.BeginRename(target));
        tree.OnTextInput(new MacTextInputEventArgs("_Temp"));
        Assert.Equal("StorageService_Temp", tree.RenameDraftText);
        tree.CancelRename();
        Assert.Null(tree.RenamingNode);
        Assert.Equal("StorageService", target.Label);
        Assert.Single(renamedEvents);
    }

    [Fact]
    public void MacTreeDataGrid_HierarchicalRecursiveSortingAndAncestorPreservingFiltering()
    {
        var grid = new MacTreeDataGrid
        {
            HeaderHeight = 32f,
            RowHeight = 28f
        }
            .AddColumn("name", "Name", width: 200f)
            .AddColumn("size", "Size", width: 100f, MacTextAlignment.End);

        var zeta = new MacTreeNode("zeta", "Zeta", MacIconGlyph.Folder, columnValues: new Dictionary<string, string> { ["size"] = "20" })
        {
            IsExpanded = true
        };
        var gamma = zeta.AddChild(new MacTreeNode("g", "Gamma", columnValues: new Dictionary<string, string> { ["size"] = "300" }));
        var alpha = zeta.AddChild(new MacTreeNode("a", "Alpha", columnValues: new Dictionary<string, string> { ["size"] = "50" }));
        var beta = zeta.AddChild(new MacTreeNode("b", "Beta", columnValues: new Dictionary<string, string> { ["size"] = "100" }));

        // AlphaRoot stays collapsed initially to verify ancestor-preserving filtering without mutating IsExpanded!
        var alphaRoot = new MacTreeNode("ar", "AlphaRoot", MacIconGlyph.Folder, columnValues: new Dictionary<string, string> { ["size"] = "10" })
        {
            IsExpanded = false
        };
        var hiddenMatch = alphaRoot.AddChild(new MacTreeNode("match", "TargetMatch", columnValues: new Dictionary<string, string> { ["size"] = "999" }));

        grid.AddRoot(zeta).AddRoot(alphaRoot);
        grid.SelectNode(beta);

        // 1. Recursive ascending sort by Name (column 0): roots [AlphaRoot, Zeta], Zeta children [Alpha, Beta, Gamma]
        grid.SortByColumn(0, ascending: true);
        Assert.Equal(0, grid.SortColumnIndex);
        Assert.True(grid.SortAscending);
        Assert.Equal(5, grid.VisibleRows.Count);
        Assert.Same(alphaRoot, grid.VisibleRows[0].Node);
        Assert.Same(zeta, grid.VisibleRows[1].Node);
        Assert.Same(alpha, grid.VisibleRows[2].Node);
        Assert.Same(beta, grid.VisibleRows[3].Node);
        Assert.Same(gamma, grid.VisibleRows[4].Node);
        Assert.Same(beta, grid.SelectedNode);

        // 2. Recursive numeric-aware descending sort by Size (column 1): roots [Zeta(20), AlphaRoot(10)], Zeta children [Gamma(300), Beta(100), Alpha(50)]
        grid.SortByColumn(1, ascending: false);
        Assert.Equal(1, grid.SortColumnIndex);
        Assert.False(grid.SortAscending);
        Assert.Same(zeta, grid.VisibleRows[0].Node);
        Assert.Same(gamma, grid.VisibleRows[1].Node);
        Assert.Same(beta, grid.VisibleRows[2].Node);
        Assert.Same(alpha, grid.VisibleRows[3].Node);
        Assert.Same(alphaRoot, grid.VisibleRows[4].Node);
        Assert.Same(beta, grid.SelectedNode);

        // 3. Ancestor-preserving FilterText reveals collapsed match & ancestor chain without mutating IsExpanded
        Assert.False(alphaRoot.IsExpanded);
        grid.FilterText = "TargetMatch";
        Assert.Equal(2, grid.VisibleRows.Count);
        Assert.Same(alphaRoot, grid.VisibleRows[0].Node);
        Assert.Equal(0, grid.VisibleRows[0].Depth);
        Assert.Same(hiddenMatch, grid.VisibleRows[1].Node);
        Assert.Equal(1, grid.VisibleRows[1].Depth);
        Assert.False(alphaRoot.IsExpanded);

        LayoutAndRender(grid, 360f, 220f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        // 4. Clearing FilterText restores exact pre-filter tree (AlphaRoot remains collapsed, TargetMatch hidden)
        grid.FilterText = null;
        Assert.Equal(5, grid.VisibleRows.Count);
        Assert.False(alphaRoot.IsExpanded);
        Assert.DoesNotContain(grid.VisibleRows, r => ReferenceEquals(r.Node, hiddenMatch));
    }

    // =========================================================================
    // 3. MacCodeEditor & MacTextArea Suite (5 tests)
    // =========================================================================

    [Fact]
    public void MacCodeEditor_HorizontalScrollVsWordWrap_AndTabStopExpansion()
    {
        var editor = new MacCodeEditor
        {
            Language = MacCodeLanguage.CSharp,
            ShowLineNumbers = true,
            WordWrap = false,
            TabSize = 4,
            Text = "var longLine = \"0123456789_ABCDEFGHIJKLMNOPQRSTUVWXYZ_0123456789_EXTRA\";\n" +
                   "\tx\n" +
                   "    x\n" +
                   "a\tb\n" +
                   "a   b"
        };

        // 1. WordWrap = false enables horizontal scrolling and ScrollOffsetX
        RecordingCanvas unwrappedCanvas = LayoutAndRender(editor, 240f, 180f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.True(editor.HorizontalScrollBar.IsVisible);
        Assert.True(editor.HorizontalScrollBar.CanScroll);

        editor.ScrollOffsetX = 110f;
        Assert.True(editor.ScrollOffsetX > 50f);

        // 2. Verify \t tab-stop expansion (TabSize = 4):
        //    "\tx" places "x" at the exact same X as "    x" (4 spaces), and
        //    "a\tb" places "b" at the exact same X as "a   b" (column 1 -> next stop 4 = 3 spaces).
        var xPositions = new List<float>();
        var bPositions = new List<float>();
        for (int i = 0; i < unwrappedCanvas.Records.Count; i++)
        {
            DrawRecord rec = unwrappedCanvas.Records[i];
            if (rec.Command != nameof(IMacCanvas.DrawText) || rec.Detail == null)
                continue;
            if (rec.Detail == "x" || rec.Detail.StartsWith("x [", StringComparison.Ordinal))
                xPositions.Add(rec.Bounds.X);
            else if (rec.Detail == "b" || rec.Detail.StartsWith("b [", StringComparison.Ordinal))
                bPositions.Add(rec.Bounds.X);
        }

        Assert.Equal(2, xPositions.Count);
        Assert.Equal(xPositions[0], xPositions[1], precision: 2);
        Assert.Equal(2, bPositions.Count);
        Assert.Equal(bPositions[0], bPositions[1], precision: 2);

        // 3. WordWrap = true resets ScrollOffsetX to 0 and hides horizontal scrollbar
        editor.WordWrap = true;
        LayoutAndRender(editor, 240f, 180f, MacTheme.Light(MacVisualStyle.Classic));
        Assert.Equal(0f, editor.ScrollOffsetX, precision: 2);
        Assert.False(editor.HorizontalScrollBar.IsVisible);
    }

    [Fact]
    public void MacCodeEditor_FindAndReplace_CtrlFCtrlH_NavigationAndAtomicReplaceAllUndo()
    {
        var editor = new MacCodeEditor
        {
            Text = "foo bar Foo baz foo"
        };

        MacWindowRoot root = HostInWindow(editor, out _, 460f, 220f);
        root.FocusManager.SetFocus(editor);

        // Ctrl+F opens Find bar (replace collapsed)
        var ctrlF = new MacKeyEventArgs(MacKey.F, MacKeyModifiers.Control);
        editor.OnKeyDown(ctrlF);
        Assert.True(ctrlF.Handled);
        Assert.True(editor.IsFindBarOpen);
        Assert.False(editor.IsReplaceMode);

        // Case-insensitive search finds 3 matches and cycles with wrap-around
        editor.FindQuery = "foo";
        Assert.Equal(3, editor.FindMatchCount);

        Assert.True(editor.FindNext());
        int firstActive = editor.ActiveFindMatchIndex;
        Assert.True(editor.FindNext());
        Assert.Equal((firstActive + 1) % 3, editor.ActiveFindMatchIndex);
        Assert.True(editor.FindPrevious());
        Assert.Equal(firstActive, editor.ActiveFindMatchIndex);

        // Case-sensitive narrows to 2 lowercase matches
        editor.FindMatchCase = true;
        Assert.Equal(2, editor.FindMatchCount);

        // Ctrl+H expands to Replace mode
        var ctrlH = new MacKeyEventArgs(MacKey.H, MacKeyModifiers.Control);
        editor.OnKeyDown(ctrlH);
        Assert.True(ctrlH.Handled);
        Assert.True(editor.IsReplaceMode);

        editor.ReplaceQuery = "qux";
        RenderBalanced(editor);

        // ReplaceCurrent replaces single match; Undo reverts
        Assert.True(editor.ReplaceCurrent());
        Assert.Equal(1, editor.FindMatchCount);
        Assert.Contains("qux", editor.Text, StringComparison.Ordinal);
        Assert.True(editor.Undo());
        Assert.Equal("foo bar Foo baz foo", editor.Text);

        // ReplaceAll replaces all 3 occurrences in ONE atomic undo step
        editor.FindMatchCase = false;
        Assert.Equal(3, editor.FindMatchCount);
        int replaced = editor.ReplaceAll();
        Assert.Equal(3, replaced);
        Assert.Equal("qux bar qux baz qux", editor.Text);

        Assert.True(editor.Undo());
        Assert.Equal("foo bar Foo baz foo", editor.Text);

        // Escape closes Find/Replace overlay
        var esc = new MacKeyEventArgs(MacKey.Escape);
        editor.OnKeyDown(esc);
        Assert.True(esc.Handled);
        Assert.False(editor.IsFindBarOpen);
    }

    [Fact]
    public void MacCodeEditor_ShiftTabUnindent_SingleAndMultiLineSelection_AndUndo()
    {
        var editor = new MacCodeEditor { TabSize = 4 };
        MacWindowRoot root = HostInWindow(editor, out _, 420f, 200f);
        root.FocusManager.SetFocus(editor);

        // 1. Single-line spaces unindent
        editor.Text = "    hello";
        editor.CaretIndex = 6;
        var shiftTab = new MacKeyEventArgs(MacKey.Tab, MacKeyModifiers.Shift);
        editor.OnKeyDown(shiftTab);
        Assert.True(shiftTab.Handled);
        Assert.Equal("hello", editor.Text);
        Assert.Equal(2, editor.CaretIndex);

        // 2. Single-line leading tab unindent
        editor.Text = "\tworld";
        editor.CaretIndex = 3;
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Tab, MacKeyModifiers.Shift));
        Assert.Equal("world", editor.Text);
        Assert.Equal(2, editor.CaretIndex);

        // 3. Multi-line selection unindent (4 spaces, 2 spaces, 1 tab; untouched 4th line) + single atomic Undo
        const string MultiBefore = "    line1\n  line2\n\tline3\n    untouched";
        editor.Text = MultiBefore;
        editor.Selection = new MacTextSelection(2, 23); // spans line 0, line 1, line 2
        editor.OnKeyDown(new MacKeyEventArgs(MacKey.Tab, MacKeyModifiers.Shift));
        Assert.Equal("line1\nline2\nline3\n    untouched", editor.Text);

        Assert.True(editor.Undo());
        Assert.Equal(MultiBefore, editor.Text);
    }

    [Fact]
    public void MacTextArea_HorizontalScrollTabStopsAndStableCachedLayoutRebuildCount()
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("\tIndented\tCol2\n");
        sb.Append("a\tb\n");
        for (int i = 0; i < 36; i++)
        {
            sb.Append("Line ");
            sb.Append(i.ToString(CultureInfo.InvariantCulture));
            sb.Append(" — 0123456789_ABCDEFGHIJKLMNOPQRSTUVWXYZ_0123456789_LONG_HORIZONTAL_EXTENT\n");
        }

        var area = new MacTextArea
        {
            WordWrap = false,
            TabSize = 4,
            ShowLineNumbers = true,
            Text = sb.ToString()
        };

        RecordingCanvas initialCanvas = LayoutAndRender(area, 260f, 150f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.True(area.HorizontalScrollBar.CanScroll);
        Assert.True(area.ScrollBar.CanScroll);

        // Verify \t tab-stop expansion (TabSize = 4): "\tIndented\tCol2" -> "    Indented    Col2" and "a\tb" -> "a   b"
        Assert.Contains(initialCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "    Indented    Col2");
        Assert.Contains(initialCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "a   b");

        long rebuildsBeforeScroll = area.CachedLayoutRebuildCount;
        Assert.True(rebuildsBeforeScroll >= 1);

        // Scroll both horizontally and vertically repeatedly; CachedLayoutRebuildCount MUST remain strictly constant!
        area.ScrollOffsetX = 90f;
        RenderBalanced(area);
        area.ScrollOffsetX = 180f;
        RenderBalanced(area);
        area.ScrollOffsetY = 120f;
        RenderBalanced(area);
        area.ScrollOffsetY = 240f;
        RenderBalanced(area);

        Assert.True(area.ScrollOffsetX > 80f);
        Assert.True(area.ScrollOffsetY > 100f);
        Assert.Equal(rebuildsBeforeScroll, area.CachedLayoutRebuildCount);

        // Re-enabling WordWrap resets ScrollOffsetX to 0 cleanly
        area.WordWrap = true;
        RenderBalanced(area);
        Assert.Equal(0f, area.ScrollOffsetX, precision: 2);
        Assert.True(area.CachedLayoutRebuildCount > rebuildsBeforeScroll);
    }

    [Fact]
    public void MacTextArea_FindReplaceCtrlFCtrlH_AndShiftTabUnindent()
    {
        var area = new MacTextArea
        {
            AcceptsTab = true,
            TabSize = 4,
            Text = "alpha beta Alpha gamma alpha"
        };

        MacWindowRoot root = HostInWindow(area, out _, 440f, 200f);
        root.FocusManager.SetFocus(area);

        // Ctrl+F opens Find bar
        var ctrlF = new MacKeyEventArgs(MacKey.F, MacKeyModifiers.Control);
        area.OnKeyDown(ctrlF);
        Assert.True(ctrlF.Handled);
        Assert.True(area.IsFindBarOpen);
        Assert.False(area.IsReplaceMode);

        area.FindQuery = "alpha";
        Assert.Equal(3, area.FindMatchCount);

        Assert.True(area.FindNext());
        int idx0 = area.ActiveFindMatchIndex;
        Assert.True(area.FindNext());
        Assert.Equal((idx0 + 1) % 3, area.ActiveFindMatchIndex);
        Assert.True(area.FindPrevious());
        Assert.Equal(idx0, area.ActiveFindMatchIndex);

        area.FindMatchCase = true;
        Assert.Equal(2, area.FindMatchCount);

        // Ctrl+H opens Replace mode
        var ctrlH = new MacKeyEventArgs(MacKey.H, MacKeyModifiers.Control);
        area.OnKeyDown(ctrlH);
        Assert.True(ctrlH.Handled);
        Assert.True(area.IsReplaceMode);

        area.ReplaceQuery = "OMEGA";
        RenderBalanced(area);

        Assert.True(area.ReplaceCurrent());
        Assert.Equal(1, area.FindMatchCount);
        Assert.True(area.Undo());
        Assert.Equal("alpha beta Alpha gamma alpha", area.Text);

        area.FindMatchCase = false;
        Assert.Equal(3, area.ReplaceAll());
        Assert.Equal("OMEGA beta OMEGA gamma OMEGA", area.Text);
        Assert.True(area.Undo());
        Assert.Equal("alpha beta Alpha gamma alpha", area.Text);

        area.OnKeyDown(new MacKeyEventArgs(MacKey.Escape));
        Assert.False(area.IsFindBarOpen);

        // Shift+Tab unindent across multi-line selection + single undo
        const string Indented = "    rowA\n\trowB\n  rowC";
        area.Text = Indented;
        area.SelectAll();
        var shiftTab = new MacKeyEventArgs(MacKey.Tab, MacKeyModifiers.Shift);
        area.OnKeyDown(shiftTab);
        Assert.True(shiftTab.Handled);
        Assert.Equal("rowA\nrowB\nrowC", area.Text);
        Assert.True(area.Undo());
        Assert.Equal(Indented, area.Text);
    }

    // =========================================================================
    // 4. MacTextField, MacSingleLineEditCore, Composite Inputs & MacForm (6 tests)
    // =========================================================================

    [Fact]
    public void MacTextField_PasswordRevealToggleAndClearButton_UpdateStateAndFireEvents()
    {
        var field = new MacTextField("Password")
        {
            IsPassword = true,
            ShowPasswordRevealButton = true,
            ShowClearButton = true,
            HidePasswordOnBlur = true,
            Text = "S3cr3t!"
        };

        var revealEvents = new List<bool>();
        int clearedEvents = 0;
        field.PasswordRevealedChanged += v => revealEvents.Add(v);
        field.Cleared += () => clearedEvents++;

        MacWindowRoot root = HostInWindow(field, out _, 320f, 120f);
        root.FocusManager.SetFocus(field);

        // Initially masked as bullets, with both trailing accessory bounds visible
        Assert.False(field.IsPasswordRevealed);
        Assert.False(field.PasswordRevealButtonBounds.IsEmpty);
        Assert.False(field.ClearButtonBounds.IsEmpty);

        RecordingCanvas maskedCanvas = RenderBalanced(field);
        Assert.Contains(maskedCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "\u2022\u2022\u2022\u2022\u2022\u2022\u2022");
        Assert.DoesNotContain(maskedCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "S3cr3t!");

        // Click password reveal eye toggle -> reveals plaintext
        MacRect eyeRect = field.PasswordRevealButtonBounds;
        var eyeClick = new MacPointerEventArgs(new MacPoint(eyeRect.CenterX, eyeRect.CenterY), MacPointerButton.Left);
        field.OnPointerPressed(eyeClick);
        Assert.True(eyeClick.Handled);
        Assert.True(field.IsPasswordRevealed);
        Assert.Equal(new[] { true }, revealEvents);

        RecordingCanvas revealedCanvas = RenderBalanced(field);
        Assert.Contains(revealedCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "S3cr3t!");

        // Losing focus automatically re-masks password when HidePasswordOnBlur == true
        root.FocusManager.ClearFocus();
        Assert.False(field.IsPasswordRevealed);
        Assert.Equal(new[] { true, false }, revealEvents);

        // Re-focus and click trailing clear (×) pill button -> clears text, fires Cleared, supports Undo
        root.FocusManager.SetFocus(field);
        MacRect clearRect = field.ClearButtonBounds;
        Assert.False(clearRect.IsEmpty);
        var clearClick = new MacPointerEventArgs(new MacPoint(clearRect.CenterX, clearRect.CenterY), MacPointerButton.Left);
        field.OnPointerPressed(clearClick);
        Assert.True(clearClick.Handled);
        Assert.Equal(string.Empty, field.Text);
        Assert.Equal(1, clearedEvents);
        Assert.True(field.ClearButtonBounds.IsEmpty);
        Assert.True(field.CanUndo);
        Assert.True(field.Undo());
        Assert.Equal("S3cr3t!", field.Text);
    }

    [Fact]
    public void MacTextField_RichImeClauseUnderlines_RenderDistinctClausesOnRecordingCanvasAndSkia()
    {
        MacTheme theme = MacTheme.Light(MacVisualStyle.Classic);
        var field = new MacTextField { Text = "Go ", LocalTheme = theme };
        MacWindowRoot root = HostInWindow(field, out _, 320f, 120f, theme);
        root.FocusManager.SetFocus(field);
        field.CaretIndex = 3;

        var clauses = new[]
        {
            new MacImeClauseSpan(0, 2, MacImeClauseAttribute.TargetConverted),
            new MacImeClauseSpan(2, 1, MacImeClauseAttribute.Converted),
            new MacImeClauseSpan(3, 1, MacImeClauseAttribute.InputError)
        };

        var imeArgs = new MacImeCompositionEventArgs("にほんご", cursorIndex: 2, isActive: true, isCommitted: false)
        {
            Clauses = clauses
        };
        field.OnImeComposition(imeArgs);

        Assert.True(imeArgs.Handled);
        Assert.True(field.IsImeComposing);
        Assert.Equal("にほんご", field.ImeCompositionText);
        Assert.Equal(3, field.ImeCompositionClauses.Count);
        Assert.True(field.GetImeCaretRect().HasValue);

        // 1. RecordingCanvas verification: spliced pre-edit text + distinct horizontal clause underlines
        RecordingCanvas recCanvas = RenderBalanced(field);
        Assert.Contains(recCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "Go にほんご");

        IReadOnlyList<DrawRecord> lineRecords = recCanvas.GetRecords(nameof(IMacCanvas.DrawLine));
        Assert.Contains(lineRecords, r => r.Color.HasValue && r.Color.Value == theme.AccentColor && r.Bounds.Width > 1f && r.Bounds.Height <= 0.5f && r.Detail != null && r.Detail.IndexOf("w=2", StringComparison.Ordinal) >= 0);
        Assert.Contains(lineRecords, r => r.Color.HasValue && r.Color.Value == theme.SecondaryLabelColor && r.Bounds.Width > 1f && r.Bounds.Height <= 0.5f && r.Detail != null && r.Detail.IndexOf("w=1", StringComparison.Ordinal) >= 0);
        Assert.Contains(lineRecords, r => r.Color.HasValue && r.Color.Value.R > 210 && r.Color.Value.G < 90 && r.Bounds.Width > 1f && r.Bounds.Height <= 0.5f && r.Detail != null && r.Detail.IndexOf("w=1.75", StringComparison.Ordinal) >= 0);

        // 2. Skia pixel verification: accent-blue TargetConverted and red InputError horizontal underline rows render visibly
        byte[] pngBytes = SkiaSnapshotExporter.RenderToPngBytes(
            new MacSize(320f, 120f),
            dpiScale: 1f,
            (canvas, _) =>
            {
                canvas.Clear(MacColor.White);
                field.Render(canvas);
            });

        using SKBitmap? bitmap = SKBitmap.Decode(pngBytes);
        Assert.NotNull(bitmap);

        int maxAccentBlueInSingleRow = 0;
        int maxErrorRedInSingleRow = 0;
        int scanTop = Math.Max(0, (int)Math.Floor(field.Bounds.Top) + 6);
        int scanBottom = Math.Min(bitmap!.Height - 4, (int)Math.Ceiling(field.Bounds.Bottom) - 4);
        for (int y = scanTop; y < scanBottom; y++)
        {
            int rowAccentBlue = 0;
            int rowErrorRed = 0;
            for (int x = 10; x < 240 && x < bitmap.Width; x++)
            {
                SKColor px = bitmap.GetPixel(x, y);
                if (px.Blue > 160 && px.Blue - px.Red > 60)
                    rowAccentBlue++;
                if (px.Red > 170 && px.Red - px.Green > 60 && px.Red - px.Blue > 60)
                    rowErrorRed++;
            }

            if (rowAccentBlue > maxAccentBlueInSingleRow)
                maxAccentBlueInSingleRow = rowAccentBlue;
            if (rowErrorRed > maxErrorRedInSingleRow)
                maxErrorRedInSingleRow = rowErrorRed;
        }

        Assert.True(maxAccentBlueInSingleRow >= 6, "Expected horizontal accent-colored TargetConverted IME clause underline pixels on Skia surface.");
        Assert.True(maxErrorRedInSingleRow >= 4, "Expected horizontal red-colored InputError IME clause underline pixels on Skia surface.");

        // 3. Commit IME composition clears clauses and inserts final text
        field.OnImeComposition(new MacImeCompositionEventArgs("日本語", cursorIndex: 3, isActive: false, isCommitted: true));
        Assert.False(field.IsImeComposing);
        Assert.Empty(field.ImeCompositionClauses);
        Assert.Equal("Go 日本語", field.Text);
    }

    [Fact]
    public void MacSingleLineEditCore_GraphemeAtomicZwjEmoji_WordNav_Clipboard_UndoRedo_AndIme()
    {
        const string FamilyEmoji = "\U0001F468\u200D\U0001F469\u200D\U0001F467\u200D\U0001F466"; // 11 UTF-16 code units, 1 grapheme
        var clipboard = new InMemoryClipboard();
        var core = new MacSingleLineEditCore();

        // 1. Grapheme-atomic ZWJ emoji stepping, selection & atomic Backspace + Undo/Redo
        core.SetTextProgrammatic("A" + FamilyEmoji + "B", resetUndo: true);
        Assert.Equal(1 + FamilyEmoji.Length + 1, core.CaretIndex);

        core.HandleKeyDown(new MacKeyEventArgs(MacKey.Left), clipboard); // before 'B'
        Assert.Equal(1 + FamilyEmoji.Length, core.CaretIndex);

        core.HandleKeyDown(new MacKeyEventArgs(MacKey.Left), clipboard); // jumps entire ZWJ emoji atomically -> 1
        Assert.Equal(1, core.CaretIndex);

        core.HandleKeyDown(new MacKeyEventArgs(MacKey.Right, MacKeyModifiers.Shift), clipboard); // selects whole ZWJ emoji
        Assert.Equal(FamilyEmoji, core.SelectedText);

        core.HandleKeyDown(new MacKeyEventArgs(MacKey.Backspace), clipboard);
        Assert.Equal("AB", core.Text);
        Assert.True(core.Undo());
        Assert.Equal("A" + FamilyEmoji + "B", core.Text);
        Assert.True(core.Redo());
        Assert.Equal("AB", core.Text);

        // 2. Ctrl+Arrow word navigation, Ctrl+Backspace word deletion, Clipboard Copy/Cut/Paste & Undo/Redo
        core.SetTextProgrammatic("hello world_123 foo", resetUndo: true);
        core.HandleKeyDown(new MacKeyEventArgs(MacKey.Left, MacKeyModifiers.Control), clipboard); // before "foo" (index 16)
        Assert.Equal(16, core.CaretIndex);

        core.HandleKeyDown(new MacKeyEventArgs(MacKey.Backspace, MacKeyModifiers.Control), clipboard); // deletes "world_123 "
        Assert.Equal("hello foo", core.Text);

        core.HandleKeyDown(new MacKeyEventArgs(MacKey.Home), clipboard);
        core.HandleKeyDown(new MacKeyEventArgs(MacKey.Right, MacKeyModifiers.Control | MacKeyModifiers.Shift), clipboard);
        Assert.Equal("hello", core.SelectedText);

        core.HandleKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control), clipboard);
        Assert.Equal("hello", clipboard.GetText());

        core.HandleKeyDown(new MacKeyEventArgs(MacKey.X, MacKeyModifiers.Control), clipboard);
        Assert.Equal(" foo", core.Text);

        core.HandleKeyDown(new MacKeyEventArgs(MacKey.End), clipboard);
        core.HandleKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control), clipboard);
        Assert.Equal(" foohello", core.Text);

        Assert.True(core.Undo());
        Assert.Equal(" foo", core.Text);
        Assert.True(core.Redo());
        Assert.Equal(" foohello", core.Text);

        // 3. Inline IME pre-edit with clauses -> spliced display text -> commit
        var preedit = new MacImeCompositionEventArgs("かな", cursorIndex: 1, isActive: true, isCommitted: false)
        {
            Clauses = new[] { new MacImeClauseSpan(0, 2, MacImeClauseAttribute.TargetConverted) }
        };
        Assert.True(core.HandleImeComposition(preedit));
        Assert.True(core.IsComposingIme);
        Assert.Equal("かな", core.ImePreeditText);
        Assert.Single(core.ImeClauses);

        string display = core.GetDisplayTextWithPreedit(out int preStart, out int preLen, out int visualCaret);
        Assert.Equal(" foohelloかな", display);
        Assert.Equal(9, preStart);
        Assert.Equal(2, preLen);
        Assert.Equal(10, visualCaret);

        Assert.True(core.HandleImeComposition(new MacImeCompositionEventArgs("仮名", cursorIndex: 2, isActive: false, isCommitted: true)));
        Assert.False(core.IsComposingIme);
        Assert.Equal(" foohello仮名", core.Text);
    }

    [Fact]
    public void MacAutoCompleteBox_AndMacEditableComboBox_SupportFullEditingInlineImeAndGetImeCaretRect()
    {
        // Part A: MacAutoCompleteBox
        var autoBox = new MacAutoCompleteBox("Search cities...")
            .AddItems(new[] { "Tokyo", "Toronto", "Osaka" });

        MacWindowRoot autoRoot = HostInWindow(autoBox, out InMemoryClipboard autoClip, 280f, 180f);
        autoRoot.FocusManager.SetFocus(autoBox);

        autoBox.OnTextInput(new MacTextInputEventArgs("To"));
        Assert.Equal("To", autoBox.Text);
        Assert.Equal(2, autoBox.FilteredItems.Count);
        Assert.True(autoBox.IsDropDownOpen);

        autoBox.SelectAll();
        Assert.Equal("To", autoBox.SelectedText);
        autoBox.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.Equal("To", autoClip.GetText());
        autoBox.OnKeyDown(new MacKeyEventArgs(MacKey.X, MacKeyModifiers.Control));
        Assert.Equal(string.Empty, autoBox.Text);
        autoBox.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));
        Assert.Equal("To", autoBox.Text);
        Assert.True(autoBox.Undo());
        Assert.Equal(string.Empty, autoBox.Text);
        Assert.True(autoBox.Redo());
        Assert.Equal("To", autoBox.Text);

        Assert.True(autoBox.SupportsInlineImeComposition);
        MacRect? autoCaretBefore = autoBox.GetImeCaretRect();
        Assert.True(autoCaretBefore.HasValue);

        autoBox.OnImeComposition(new MacImeCompositionEventArgs("にほん", cursorIndex: 3, isActive: true, isCommitted: false)
        {
            Clauses = new[] { new MacImeClauseSpan(0, 3, MacImeClauseAttribute.TargetConverted) }
        });
        Assert.True(autoBox.IsImeComposing);
        Assert.Equal("にほん", autoBox.ImeCompositionText);
        MacRect? autoCaretDuring = autoBox.GetImeCaretRect();
        Assert.True(autoCaretDuring.HasValue);
        Assert.True(autoCaretDuring!.Value.X > autoCaretBefore!.Value.X);

        RecordingCanvas autoCanvas = RenderBalanced(autoBox);
        Assert.Contains(autoCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "Toにほん");

        autoBox.OnImeComposition(new MacImeCompositionEventArgs("東京", cursorIndex: 2, isActive: false, isCommitted: true));
        Assert.False(autoBox.IsImeComposing);
        Assert.Equal("To東京", autoBox.Text);

        // Part B: MacEditableComboBox
        var combo = new MacEditableComboBox("Country")
            .AddItem("us", "United States")
            .AddItem("jp", "Japan");

        MacWindowRoot comboRoot = HostInWindow(combo, out InMemoryClipboard comboClip, 280f, 180f);
        comboRoot.FocusManager.SetFocus(combo);

        combo.OnTextInput(new MacTextInputEventArgs("Unit"));
        Assert.Equal("Unit", combo.Text);
        combo.SelectAll();
        combo.Copy();
        Assert.Equal("Unit", comboClip.GetText());
        combo.Cut();
        Assert.Equal(string.Empty, combo.Text);
        combo.Paste();
        Assert.Equal("Unit", combo.Text);
        Assert.True(combo.Undo());
        Assert.Equal(string.Empty, combo.Text);
        Assert.True(combo.Redo());
        Assert.Equal("Unit", combo.Text);

        Assert.True(combo.SupportsInlineImeComposition);
        MacRect? comboCaretBefore = combo.GetImeCaretRect();
        Assert.True(comboCaretBefore.HasValue);

        combo.OnImeComposition(new MacImeCompositionEventArgs("にほん", cursorIndex: 3, isActive: true, isCommitted: false)
        {
            Clauses = new[] { new MacImeClauseSpan(0, 3, MacImeClauseAttribute.TargetConverted) }
        });
        Assert.True(combo.IsImeComposing);
        MacRect? comboCaretDuring = combo.GetImeCaretRect();
        Assert.True(comboCaretDuring.HasValue);
        Assert.True(comboCaretDuring!.Value.X > comboCaretBefore!.Value.X);

        RecordingCanvas comboCanvas = RenderBalanced(combo);
        Assert.Contains(comboCanvas.Records, r => r.Command == nameof(IMacCanvas.DrawText) && r.Detail == "Unitにほん");

        combo.OnImeComposition(new MacImeCompositionEventArgs("日本", cursorIndex: 2, isActive: false, isCommitted: true));
        Assert.False(combo.IsImeComposing);
        Assert.Equal("Unit日本", combo.Text);
    }

    [Fact]
    public void MacTagInput_AndMacCommandPalette_SupportFullEditingInlineImeAndGetImeCaretRect()
    {
        // Part A: MacTagInput
        var tagInput = new MacTagInput("Add tags...");
        MacWindowRoot tagRoot = HostInWindow(tagInput, out InMemoryClipboard tagClip, 340f, 120f);
        tagRoot.FocusManager.SetFocus(tagInput);

        tagInput.OnTextInput(new MacTextInputEventArgs("design"));
        Assert.Equal("design", tagInput.InputText);
        tagInput.SelectAll();
        tagInput.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.Equal("design", tagClip.GetText());
        tagInput.OnKeyDown(new MacKeyEventArgs(MacKey.X, MacKeyModifiers.Control));
        Assert.Equal(string.Empty, tagInput.InputText);
        tagInput.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));
        Assert.Equal("design", tagInput.InputText);
        tagInput.Undo();
        Assert.Equal(string.Empty, tagInput.InputText);
        tagInput.Redo();
        Assert.Equal("design", tagInput.InputText);

        Assert.True(tagInput.SupportsInlineImeComposition);
        MacRect? tagCaretBefore = tagInput.GetImeCaretRect();
        Assert.True(tagCaretBefore.HasValue);

        tagInput.OnImeComposition(new MacImeCompositionEventArgs("たぐ", cursorIndex: 2, isActive: true, isCommitted: false));
        Assert.True(tagInput.IsImeComposing);
        Assert.Equal("たぐ", tagInput.ImeCompositionText);
        MacRect? tagCaretDuring = tagInput.GetImeCaretRect();
        Assert.True(tagCaretDuring.HasValue);
        Assert.True(tagCaretDuring!.Value.X > tagCaretBefore!.Value.X);
        RenderBalanced(tagInput);

        // Comma-terminated IME commit creates a tag chip cleanly
        tagInput.OnImeComposition(new MacImeCompositionEventArgs("タグ,", cursorIndex: 3, isActive: false, isCommitted: true));
        Assert.False(tagInput.IsImeComposing);
        Assert.Contains("designタグ", tagInput.Tags);

        // Part B: MacCommandPalette
        var palette = new MacCommandPalette(new[]
        {
            new MacCommandPaletteItem("open", "Open File", "File", "Ctrl+O"),
            new MacCommandPaletteItem("save", "Save All", "File", "Ctrl+S"),
            new MacCommandPaletteItem("fmt", "Format Document", "Edit", "Shift+Alt+F")
        });

        var hostPanel = new MacBorder();
        MacWindowRoot palRoot = HostInWindow(hostPanel, out InMemoryClipboard palClip, 720f, 440f);
        palette.Open(palRoot.PopupLayer);
        palRoot.FocusManager.SetFocus(palette);
        palRoot.Measure(new MacSize(720f, 440f));
        palRoot.Arrange(new MacRect(0f, 0f, 720f, 440f));

        palette.OnTextInput(new MacTextInputEventArgs("Open"));
        Assert.Equal("Open", palette.Query);
        Assert.Equal("Open File", Assert.Single(palette.FilteredItems).Title);

        palette.SelectAll();
        palette.OnKeyDown(new MacKeyEventArgs(MacKey.C, MacKeyModifiers.Control));
        Assert.Equal("Open", palClip.GetText());
        palette.OnKeyDown(new MacKeyEventArgs(MacKey.X, MacKeyModifiers.Control));
        Assert.Equal(string.Empty, palette.Query);
        palette.OnKeyDown(new MacKeyEventArgs(MacKey.V, MacKeyModifiers.Control));
        Assert.Equal("Open", palette.Query);
        palette.Undo();
        Assert.Equal(string.Empty, palette.Query);
        palette.Redo();
        Assert.Equal("Open", palette.Query);

        Assert.True(palette.SupportsInlineImeComposition);
        MacRect? palCaretBefore = palette.GetImeCaretRect();
        Assert.True(palCaretBefore.HasValue);

        palette.OnImeComposition(new MacImeCompositionEventArgs("ふぁいる", cursorIndex: 4, isActive: true, isCommitted: false));
        Assert.True(palette.IsImeComposing);
        Assert.Equal("ふぁいる", palette.ImeCompositionText);
        MacRect? palCaretDuring = palette.GetImeCaretRect();
        Assert.True(palCaretDuring.HasValue);
        Assert.True(palCaretDuring!.Value.X > palCaretBefore!.Value.X);
        RenderBalanced(palRoot);

        palette.OnImeComposition(new MacImeCompositionEventArgs("開く", cursorIndex: 2, isActive: false, isCommitted: true));
        Assert.False(palette.IsImeComposing);
        Assert.Equal("Open開く", palette.Query);
    }

    [Fact]
    public void MacForm_HorizontalLayoutMode_SubmitOnEnter_AndResetClearsErrorsAndFiresFormReset()
    {
        var nameInput = new MacTextField("Username");
        var bioInput = new MacTextArea("Bio");
        var submitButton = new MacPushButton("Save");

        int fieldResetCallbacks = 0;
        var nameField = new MacFormField(
            "Username",
            nameInput,
            isRequired: true,
            validator: () => nameInput.Text.Length >= 3
                ? MacValidationResult.Success
                : MacValidationResult.Error("Username must be at least 3 characters."))
        {
            InitialValue = "guest",
            OnReset = () => fieldResetCallbacks++
        };

        var bioField = new MacFormField("Bio", bioInput)
        {
            InitialValue = "hello"
        };

        var form = new MacForm
        {
            LayoutMode = MacFormLayoutMode.Horizontal,
            LabelWidth = 120f,
            LabelGap = 16f,
            SubmitOnEnter = true
        };
        form.AddField(nameField)
            .AddField(bioField)
            .BindSubmitButton(submitButton);

        int submittedCount = 0;
        int formResetCount = 0;
        form.Submitted += () => submittedCount++;
        form.FormReset += () => formResetCount++;

        MacWindowRoot root = HostInWindow(form, out _, 480f, 320f);

        // 1. Horizontal layout aligns inputs and validation error captions to LabelWidth + LabelGap = 136px
        Assert.Equal(MacFormLayoutMode.Horizontal, nameField.LayoutMode);
        Assert.Equal(MacTextAlignment.End, nameField.LabelAlignment);
        Assert.Equal(136f, nameInput.Bounds.X, precision: 2);
        Assert.Equal(136f, bioInput.Bounds.X, precision: 2);

        nameInput.Text = "ab";
        MacValidationResult invalidResult = form.ValidateAll();
        Assert.False(invalidResult.IsValid);
        Assert.False(form.IsValid);
        Assert.Single(form.Errors);
        Assert.False(submitButton.IsEnabled);

        root.Measure(new MacSize(480f, 320f));
        root.Arrange(new MacRect(0f, 0f, 480f, 320f));
        RecordingCanvas errorCanvas = RenderBalanced(form);
        DrawRecord errorCaption = FindDrawTextRecord(errorCanvas, "Username must be at least 3 characters.");
        Assert.True(errorCaption.Bounds.X >= 136f, "Expected horizontal form error caption to align under the input column.");

        // 2. SubmitOnEnter submits from focused single-line MacTextField, ignores MacTextArea, and respects SubmitOnEnter=false
        nameInput.Text = "alice";
        root.FocusManager.SetFocus(nameInput);
        var enterOnField = new MacKeyEventArgs(MacKey.Enter);
        root.OnKeyDown(enterOnField);
        Assert.True(enterOnField.Handled);
        Assert.Equal(1, submittedCount);

        bioInput.Text = "line1";
        bioInput.CaretIndex = 5;
        root.FocusManager.SetFocus(bioInput);
        root.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(1, submittedCount); // multi-line MacTextArea receives newline, does NOT trigger form submit
        Assert.Equal("line1\n", bioInput.Text);

        form.SubmitOnEnter = false;
        root.FocusManager.SetFocus(nameInput);
        root.OnKeyDown(new MacKeyEventArgs(MacKey.Enter));
        Assert.Equal(1, submittedCount);

        // 3. Reset() clears errors, restores InitialValues, resets IsDirty, re-enables SubmitButton, and fires FormReset
        nameInput.Text = string.Empty;
        form.ValidateAll();
        form.MarkDirty();
        Assert.False(form.IsValid);
        Assert.True(form.IsDirty);
        Assert.False(submitButton.IsEnabled);

        form.Reset();
        Assert.Equal(1, formResetCount);
        Assert.Equal(1, fieldResetCallbacks);
        Assert.True(form.IsValid);
        Assert.Empty(form.Errors);
        Assert.False(nameField.HasError);
        Assert.False(form.IsDirty);
        Assert.True(submitButton.IsEnabled);
        Assert.Equal("guest", nameInput.Text);
        Assert.Equal("hello", bioInput.Text);
    }
}
