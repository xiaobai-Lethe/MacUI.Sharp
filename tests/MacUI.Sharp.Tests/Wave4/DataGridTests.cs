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

public sealed class DataGridTests
{
    private sealed class PerfRecord
    {
        public PerfRecord(int id, string name, double amount)
        {
            Id = id;
            Name = name;
            Amount = amount;
        }

        public int Id { get; }
        public string Name { get; }
        public double Amount { get; }
    }

    private static RecordingCanvas LayoutAndRender(
        MacElement element,
        float width = 640f,
        float height = 360f,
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
    // 1. 100,000-Row O(visible) Virtualization Proof & Performance Budget
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataGrid_100000Rows_VirtualizesStrictlyOVisibleAndRendersUnder200Ms()
    {
        const int TotalRows = 100_000;
        var data = new object[TotalRows];
        for (int i = 0; i < TotalRows; i++)
        {
            data[i] = new PerfRecord(i, "Row-" + i.ToString(CultureInfo.InvariantCulture), (i % 500) * 1.25);
        }

        var grid = new MacDataGrid
        {
            HeaderHeight = 32f,
            RowHeight = 30f,
            LocalTheme = MacTheme.Light(MacVisualStyle.LiquidGlass)
        };

        grid.AddColumn(new MacDataGridColumn("Id", "ID", width: 90f, MacTextAlignment.End)
        {
            ValueSelector = o => ((PerfRecord)o).Id.ToString(CultureInfo.InvariantCulture)
        });
        grid.AddColumn(new MacDataGridColumn("Name", "Name", width: 220f)
        {
            ValueSelector = o => ((PerfRecord)o).Name
        });
        grid.AddColumn(new MacDataGridColumn("Amount", "Amount", width: 140f, MacTextAlignment.End)
        {
            ValueSelector = o => ((PerfRecord)o).Amount.ToString("0.00", CultureInfo.InvariantCulture)
        });

        grid.SetItems(data);
        Assert.Equal(TotalRows, grid.Items.Count);
        Assert.Equal(TotalRows, grid.ViewItems.Count);

        var sw = Stopwatch.StartNew();
        grid.Measure(new MacSize(640f, 400f));
        grid.Arrange(new MacRect(0f, 0f, 640f, 400f));

        var topCanvas = new RecordingCanvas();
        grid.Render(topCanvas);
        sw.Stop();

        Assert.Equal(0, topCanvas.SaveDepth);
        Assert.InRange(grid.LastRenderedRowCount, 1, 39);
        Assert.True(
            sw.ElapsedMilliseconds < 200,
            string.Format(CultureInfo.InvariantCulture, "Expected 100k-row virtualized layout+render < 200ms, actual {0}ms.", sw.ElapsedMilliseconds));
        Assert.Contains(topCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Row-0");
        Assert.DoesNotContain(topCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Row-50000");

        // Scroll deep into the middle (row 50,000) and verify strict O(visible) rendering again
        var scrollSw = Stopwatch.StartNew();
        grid.ScrollToRow(50_000);
        var midCanvas = new RecordingCanvas();
        grid.Render(midCanvas);
        scrollSw.Stop();

        Assert.Equal(0, midCanvas.SaveDepth);
        Assert.InRange(grid.LastRenderedRowCount, 1, 39);
        Assert.True(scrollSw.ElapsedMilliseconds < 200);
        Assert.Contains(midCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Row-50000");
        Assert.DoesNotContain(midCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Row-0");
    }

    // -------------------------------------------------------------------------
    // 2. Sorting (Ascending / Descending / None) & Filtering (SetFilter)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataGrid_SortByCyclesAndOrdersRows_AndSetFilterProjectsViewItems()
    {
        var table = new MacTableView()
            .AddColumn("Name", "Name", width: 180f)
            .AddColumn("Score", "Score", width: 100f, MacTextAlignment.End)
            .AddColumn("Team", "Team", width: 120f)
            .AddRow(("Name", "Charlie"), ("Score", 70), ("Team", "Core"))
            .AddRow(("Name", "Alice"), ("Score", 95), ("Team", "Design"))
            .AddRow(("Name", "Bob"), ("Score", 82), ("Team", "Core"))
            .AddRow(("Name", "Diana"), ("Score", 91), ("Team", "Platform"));

        var sortEvents = new List<(string Key, MacSortDirection Dir)>();
        table.SortChanged += (k, d) => sortEvents.Add((k, d));

        // Explicit Ascending sort by Name
        table.SortBy("Name", MacSortDirection.Ascending);
        Assert.Equal("Name", table.SortColumnKey);
        Assert.Equal(MacSortDirection.Ascending, table.SortDirection);
        Assert.Equal("Alice", ((MacDataGridRow)table.ViewItems[0]).GetText("Name"));
        Assert.Equal("Diana", ((MacDataGridRow)table.ViewItems[3]).GetText("Name"));

        // Cycling via SortBy("Name") -> Descending
        table.SortBy("Name");
        Assert.Equal(MacSortDirection.Descending, table.SortDirection);
        Assert.Equal("Diana", ((MacDataGridRow)table.ViewItems[0]).GetText("Name"));
        Assert.Equal("Alice", ((MacDataGridRow)table.ViewItems[3]).GetText("Name"));

        // Cycling via SortBy("Name") -> None restores original insertion order
        table.SortBy("Name");
        Assert.Null(table.SortColumnKey);
        Assert.Equal(MacSortDirection.None, table.SortDirection);
        Assert.Equal("Charlie", ((MacDataGridRow)table.ViewItems[0]).GetText("Name"));

        // Numeric sorting on Score
        table.SortBy("Score", MacSortDirection.Descending);
        Assert.Equal("95", ((MacDataGridRow)table.ViewItems[0]).GetText("Score"));
        Assert.Equal("70", ((MacDataGridRow)table.ViewItems[3]).GetText("Score"));

        // Case-insensitive SetFilter narrows ViewItems while preserving full Items list
        table.SetFilter("core");
        Assert.Equal(4, table.Items.Count);
        Assert.Equal(2, table.ViewItems.Count);
        // Maintains active Score Descending sort (Bob 82 before Charlie 70)
        Assert.Equal("Bob", ((MacDataGridRow)table.ViewItems[0]).GetText("Name"));
        Assert.Equal("Charlie", ((MacDataGridRow)table.ViewItems[1]).GetText("Name"));

        // Unmatched filter renders empty state cleanly
        table.SetFilter("nonexistent-team");
        Assert.Empty(table.ViewItems);
        RecordingCanvas emptyCanvas = LayoutAndRender(table, 480f, 240f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(emptyCanvas.Records, r => r.Command == "DrawText" && r.Detail == "No Matching Results");

        // Clearing filter restores all rows
        table.SetFilter(null);
        Assert.Equal(4, table.ViewItems.Count);
        Assert.Equal(4, sortEvents.Count);
    }

    // -------------------------------------------------------------------------
    // 3. Column Resizing Bounds (MinWidth / MaxWidth) & Pointer Drag
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataGrid_ColumnResizeDrag_RespectsMinAndMaxWidthBounds()
    {
        var colA = new MacDataGridColumn("A", "Column A", width: 150f)
        {
            MinWidth = 80f,
            MaxWidth = 240f,
            IsResizable = true
        };
        var colB = new MacDataGridColumn("B", "Column B", width: 160f);

        var grid = new MacDataGrid
        {
            HeaderHeight = 32f
        };
        grid.AddColumn(colA).AddColumn(colB);
        grid.AddItem(new MacDataGridRow(("A", "Alpha"), ("B", "Beta")));

        LayoutAndRender(grid, 500f, 200f, MacTheme.Light(MacVisualStyle.Classic));

        // Grab resize handle on right border of Column A (x = 150, y = 16)
        var press = new MacPointerEventArgs(new MacPoint(150f, 16f), MacPointerButton.Left);
        grid.OnPointerPressed(press);
        Assert.True(press.Handled);
        Assert.Equal(MacCursorType.ResizeHorizontal, grid.Cursor);

        // Drag far right (+200px) -> clamped to MaxWidth (240)
        grid.OnPointerMoved(new MacPointerEventArgs(new MacPoint(350f, 16f), MacPointerButton.Left));
        Assert.Equal(240f, colA.Width, precision: 2);

        // Drag far left (-120px from start = 30px) -> clamped to MinWidth (80)
        grid.OnPointerMoved(new MacPointerEventArgs(new MacPoint(30f, 16f), MacPointerButton.Left));
        Assert.Equal(80f, colA.Width, precision: 2);

        // Drag to valid intermediate width (+30px from 150 -> 180)
        grid.OnPointerMoved(new MacPointerEventArgs(new MacPoint(180f, 16f), MacPointerButton.Left));
        Assert.Equal(180f, colA.Width, precision: 2);

        var release = new MacPointerEventArgs(new MacPoint(180f, 16f), MacPointerButton.Left);
        grid.OnPointerReleased(release);
        Assert.True(release.Handled);
    }

    // -------------------------------------------------------------------------
    // 4. Selection Modes: Single, Multiple (Ctrl Toggle), and Range (Shift)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataGrid_SupportsSingleMultipleAndRangeSelection()
    {
        var table = new MacTableView()
            .AddColumn("Name", "Name", width: 200f);

        for (int i = 0; i < 6; i++)
            table.AddRow(("Name", "Item " + i.ToString(CultureInfo.InvariantCulture)));

        int selectionEvents = 0;
        table.SelectionChanged += () => selectionEvents++;

        LayoutAndRender(table, 320f, 260f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        // Multiple mode (default): click row 1, Ctrl+click row 4, Shift+click row 3
        float headerH = table.HeaderHeight;
        float rowH = table.RowHeight;

        table.OnPointerPressed(new MacPointerEventArgs(new MacPoint(40f, headerH + rowH * 1.5f), MacPointerButton.Left));
        Assert.Single(table.Selection.SelectedIndices);
        Assert.True(table.Selection.IsSelected(1));

        table.OnPointerPressed(new MacPointerEventArgs(
            new MacPoint(40f, headerH + rowH * 4.5f),
            MacPointerButton.Left,
            MacKeyModifiers.Control));
        Assert.Equal(2, table.Selection.SelectedIndices.Count);
        Assert.True(table.Selection.IsSelected(1));
        Assert.True(table.Selection.IsSelected(4));

        // Shift+Range selection from anchor (4) to row 2 -> selects {2, 3, 4}
        table.OnPointerPressed(new MacPointerEventArgs(
            new MacPoint(40f, headerH + rowH * 2.5f),
            MacPointerButton.Left,
            MacKeyModifiers.Shift));
        Assert.Equal(3, table.Selection.SelectedIndices.Count);
        Assert.True(table.Selection.IsSelected(2));
        Assert.True(table.Selection.IsSelected(3));
        Assert.True(table.Selection.IsSelected(4));

        // Single selection mode collapses to at most one selected row
        table.Selection.SelectionMode = MacSelectionMode.Single;
        table.Selection.Select(0);
        table.Selection.Toggle(3);
        Assert.Single(table.Selection.SelectedIndices);
        Assert.Equal(3, table.Selection.PrimaryIndex);
        Assert.True(selectionEvents >= 4);

        LayoutAndRender(table, 320f, 260f, MacTheme.Dark(MacVisualStyle.Classic));
    }

    // -------------------------------------------------------------------------
    // 5. Inline Cell Editing (BeginEdit -> TextInput -> CommitEdit / CancelEdit)
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataGrid_InlineCellEditing_CommitsWithCellEditedAndRevertsOnCancelEdit()
    {
        var table = new MacTableView()
            .AddColumn("Name", "Name", width: 180f, isEditable: true)
            .AddColumn("Role", "Role", width: 140f, isEditable: false)
            .AddRow(("Name", "Alex"), ("Role", "Architect"))
            .AddRow(("Name", "Maya"), ("Role", "Designer"));

        var editedEvents = new List<(int Row, string ColKey, string Value)>();
        table.CellEdited += (r, k, v) => editedEvents.Add((r, k, v));

        LayoutAndRender(table, 400f, 200f, MacTheme.Light(MacVisualStyle.LiquidGlass));

        // Non-editable column cannot enter edit mode
        table.BeginEdit(0, "Role");
        Assert.False(table.IsEditing);

        // BeginEdit on editable column -> type text -> render inline editor -> CommitEdit
        table.BeginEdit(0, "Name");
        Assert.True(table.IsEditing);
        Assert.Equal(0, table.EditingRowIndex);
        Assert.Equal("Name", table.EditingColumnKey);
        Assert.Equal("Alex", table.EditingText);

        var textArgs = new MacTextInputEventArgs(" Rivera");
        table.OnTextInput(textArgs);
        Assert.True(textArgs.Handled);
        Assert.Equal("Alex Rivera", table.EditingText);

        // Render while inline editor is open (verifies focus ring + caret + SaveDepth == 0)
        RecordingCanvas editingCanvas = LayoutAndRender(table, 400f, 200f, MacTheme.Light(MacVisualStyle.LiquidGlass));
        Assert.Contains(editingCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Alex Rivera");

        table.CommitEdit();
        Assert.False(table.IsEditing);
        Assert.Single(editedEvents);
        Assert.Equal((0, "Name", "Alex Rivera"), editedEvents[0]);
        Assert.Equal("Alex Rivera", ((MacDataGridRow)table.ViewItems[0]).GetText("Name"));

        // BeginEdit -> modify -> CancelEdit reverts cleanly without firing CellEdited
        table.BeginEdit(1, "Name");
        Assert.True(table.IsEditing);
        table.OnTextInput(new MacTextInputEventArgs(" (Draft)"));
        Assert.Equal("Maya (Draft)", table.EditingText);

        table.CancelEdit();
        Assert.False(table.IsEditing);
        Assert.Single(editedEvents);
        Assert.Equal("Maya", ((MacDataGridRow)table.ViewItems[1]).GetText("Name"));
    }

    // -------------------------------------------------------------------------
    // 6. Summary Footer Row Rendering & Balanced Canvas Across Themes
    // -------------------------------------------------------------------------

    [Fact]
    public void MacDataGrid_ShowSummaryRow_ComputesAndRendersPinnedSummaryAcrossThemes()
    {
        var table = new MacTableView
        {
            ShowSummaryRow = true,
            ShowGridLines = true
        };

        table.AddColumn(new MacDataGridColumn("Product", "Product", width: 180f)
        {
            SummarySelector = rows => string.Format(CultureInfo.InvariantCulture, "Total ({0})", rows.Count)
        });
        table.AddColumn(new MacDataGridColumn("Price", "Price", width: 120f, MacTextAlignment.End)
        {
            SummarySelector = rows =>
            {
                double sum = 0;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (rows[i] is MacDataGridRow row && row["Price"] is double d)
                        sum += d;
                }
                return string.Format(CultureInfo.InvariantCulture, "${0:0.00}", sum);
            }
        });

        table
            .AddRow(("Product", "Mac Studio"), ("Price", 1999.0))
            .AddRow(("Product", "Studio Display"), ("Price", 1599.0));

        RecordingCanvas lightCanvas = LayoutAndRender(table, 380f, 220f, MacTheme.Light(MacVisualStyle.Classic));
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Total (2)");
        Assert.Contains(lightCanvas.Records, r => r.Command == "DrawText" && r.Detail == "$3598.00");

        RecordingCanvas darkGlassCanvas = LayoutAndRender(table, 380f, 220f, MacTheme.Dark(MacVisualStyle.LiquidGlass));
        Assert.Contains(darkGlassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "Total (2)");
        Assert.Contains(darkGlassCanvas.Records, r => r.Command == "DrawText" && r.Detail == "$3598.00");
    }
}
