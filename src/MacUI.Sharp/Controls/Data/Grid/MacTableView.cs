using MacUI.Sharp.Primitives;

namespace MacUI.Sharp.Controls;

/// <summary>
/// Ergonomic Apple macOS Finder-style table view specialization of <see cref="MacDataGrid"/>
/// configured with alternating row striping, borderless cells, compact 28px row rhythm,
/// and fluent <see cref="AddRow(ValueTuple{string, object}[])"/> construction helpers.
/// </summary>
public sealed class MacTableView : MacDataGrid
{
    public MacTableView()
    {
        AlternatingRows = true;
        ShowGridLines = false;
        RowHeight = 28f;
    }

    /// <summary>
    /// Appends a column definition and returns this <see cref="MacTableView"/> for fluent chaining.
    /// </summary>
    public new MacTableView AddColumn(MacDataGridColumn column)
    {
        base.AddColumn(column);
        return this;
    }

    /// <summary>
    /// Convenience overload appending a column definition and returning this <see cref="MacTableView"/>.
    /// </summary>
    public new MacTableView AddColumn(
        string key,
        string header,
        float width = 140f,
        MacTextAlignment alignment = MacTextAlignment.Start,
        bool isSortable = true,
        bool isEditable = false)
    {
        base.AddColumn(key, header, width, alignment, isSortable, isEditable);
        return this;
    }

    /// <summary>
    /// Creates and appends a <see cref="MacDataGridRow"/> from inline <c>(Key, Value)</c> cell tuples.
    /// </summary>
    public MacTableView AddRow(params (string Key, object? Value)[] cells)
    {
        AppendItem(new MacDataGridRow(cells));
        return this;
    }

    /// <summary>
    /// Creates and appends a <see cref="MacDataGridRow"/> with user <paramref name="tag"/> metadata
    /// and inline <c>(Key, Value)</c> cell tuples.
    /// </summary>
    public MacTableView AddRow(object? tag, params (string Key, object? Value)[] cells)
    {
        AppendItem(new MacDataGridRow(tag, cells));
        return this;
    }

    /// <summary>
    /// Appends an existing <see cref="MacDataGridRow"/> instance to the table.
    /// </summary>
    public MacTableView AddRow(MacDataGridRow row)
    {
        if (row == null)
            throw new ArgumentNullException(nameof(row));

        AppendItem(row);
        return this;
    }

    /// <summary>
    /// Appends multiple <see cref="MacDataGridRow"/> instances to the table.
    /// </summary>
    public MacTableView AddRows(IEnumerable<MacDataGridRow> rows)
    {
        if (rows == null)
            throw new ArgumentNullException(nameof(rows));

        foreach (MacDataGridRow row in rows)
        {
            if (row != null)
                AppendItem(row);
        }

        return this;
    }

    /// <summary>
    /// Removes all rows from the table and resets selection and scroll state.
    /// </summary>
    public void ClearRows()
    {
        ClearItems();
    }
}
