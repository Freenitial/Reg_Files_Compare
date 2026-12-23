using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Selection;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using RegCompare.Services;
using RegCompare.ViewModels;

namespace RegCompare.Views;

/// <summary>A column: its values grid, with its selection and the commands of its menu, and the grips that size it.</summary>
public partial class ColumnView : UserControl
{
    private const double MinColumnWidth = 200;
    private const double MinValuesColumnWidth = 40;

    /// <summary>The room around a text in its cell when its column is fitted to it.</summary>
    private const double CellPadding = 16;

    public ColumnView()
    {
        InitializeComponent();
        // A row selected to follow another column is brought into view inside this one's tree or grid only:
        // the request stops here, so the columns area does not scroll sideways to it.
        AddHandler(RequestBringIntoViewEvent, static (_, e) => e.Handled = true);
        HeaderFollowsRows();
        PageKeys.Attach(ValuesGrid);
        ValuesGrid.CopyOnCtrlC(() => SelectedRows is { Count: > 0 } rows ? ValueRowsText.Rows(rows) : null);
    }

    private ColumnViewModelBase? Column => DataContext as ColumnViewModelBase;

    /// <summary>The selected rows, in the order of the grid.</summary>
    private List<ValueRowViewModel> SelectedRows => ValuesGrid.Selection.SelectedItems.OfType<ValueRowViewModel>().ToList();

    // ---- The selection of the values ----------------------------------------------------------------
    // The column owns it, the grid shows it: rows picked in the grid become the column's, and those the column selects
    // to follow another one are selected in the grid.

    /// <summary>Either one is taking the selection of the other.</summary>
    private bool _syncing;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Column is not { } column) return;
        column.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(ColumnViewModelBase.SelectedValueRows)) Sync(() => SelectInGrid(column.SelectedValueRows));
        };
    }

    // The column may have a selection before it is shown: a search goes to its first result.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (Column is { } column) Sync(() => SelectInGrid(column.SelectedValueRows));
    }

    private void Sync(Action change)
    {
        if (_syncing) return;
        _syncing = true;
        try { change(); }
        finally { _syncing = false; }
    }

    private void OnValuesSelectionChanged(object? sender, SelectionChangedEventArgs e) => Sync(() =>
    {
        if (Column is not { } column) return;
        var rows = SelectedRows;
        // The last one picked goes at the end: the other columns scroll to it.
        if (e.AddedItems is [.., ValueRowViewModel last] && rows.Remove(last)) rows.Add(last);
        column.SelectedValueRows = rows;
    });

    /// <summary>Select rows in the grid, which scrolls to the last one.</summary>
    private void SelectInGrid(IReadOnlyList<ValueRowViewModel> rows)
    {
        using var update = ValuesGrid.Selection.BatchUpdate();
        ValuesGrid.Selection.Clear();
        if (rows is not [.., var last]) return;
        var selected = rows.ToHashSet();
        for (var i = 0; i < ValuesGrid.ItemCount; i++)
        {
            if (ValuesGrid.Items[i] is ValueRowViewModel row && row != last && selected.Contains(row)) ValuesGrid.Selection.Select(i);
        }
        ValuesGrid.Selection.Select(ValuesGrid.Items.IndexOf(last));
    }

    // ---- The focus ----------------------------------------------------------------------------------

    /// <summary>Give the focus to the selected value or, without any, to the selected key: the keyboard goes on from there.</summary>
    public void FocusSelection()
    {
        if (Column is { SelectedValueRows: [.., var row] }) FocusRow(ValuesGrid, row);
        else FocusTree();
    }

    /// <summary>Give the focus to the selected key.</summary>
    public void FocusTree()
    {
        if (this.GetVisualDescendants().OfType<ListBox>().FirstOrDefault(static list => list.Classes.Contains("tree")) is { SelectedItem: { } node } tree) FocusRow(tree, node);
    }

    private static void FocusRow(ListBox list, object item)
    {
        list.ScrollIntoView(item);
        list.ContainerFromItem(item)?.Focus();
    }

    // ---- Sizes --------------------------------------------------------------------------------------

    /// <summary>
    /// Keep the header of the values grid over its columns when a wide datum makes the rows scroll sideways.
    /// </summary>
    private void HeaderFollowsRows()
    {
        var shift = new TranslateTransform();
        ValuesHeader.RenderTransform = shift;
        ValuesGrid.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find<ScrollViewer>("PART_ScrollViewer") is { } rows)
                rows.ScrollChanged += (_, _) => shift.X = -rows.Offset.X;
        };
    }

    private void OnEdgeDragged(object? sender, VectorEventArgs e)
    {
        if (Column is { } column) column.ColumnWidth = Math.Max(MinColumnWidth, column.ColumnWidth + e.Vector.X);
    }

    private void OnNameGripDragged(object? sender, VectorEventArgs e)
    {
        if (Column?.Main is { } main) main.ValuesNameColumnWidth = Widened(main.ValuesNameColumnWidth, e.Vector.X);
    }

    private void OnTypeGripDragged(object? sender, VectorEventArgs e)
    {
        if (Column?.Main is { } main) main.ValuesTypeColumnWidth = Widened(main.ValuesTypeColumnWidth, e.Vector.X);
    }

    private static GridLength Widened(GridLength width, double by) => new(Math.Max(MinValuesColumnWidth, width.Value + by));

    private void OnNameGripDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Column is { } column) column.Main.ValuesNameColumnWidth = Fitted("Name", column.ValueRows.Select(static row => row.DisplayName));
        e.Handled = true;
    }

    private void OnTypeGripDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Column is { } column) column.Main.ValuesTypeColumnWidth = Fitted("Type", column.ValueRows.Select(static row => row.Type));
        e.Handled = true;
    }

    private static GridLength Fitted(string header, IEnumerable<string> cells) => new(Math.Ceiling(TextWidth.Widest(cells.Prepend(header))) + CellPadding);

    // ---- The menu of the values grid ----------------------------------------------------------------

    private void OnCopyRowsClick(object? sender, RoutedEventArgs e) => Copy(ValueRowsText.Rows);

    private void OnCopyNamesClick(object? sender, RoutedEventArgs e) => Copy(ValueRowsText.Names);

    private void OnCopyDataClick(object? sender, RoutedEventArgs e) => Copy(ValueRowsText.Data);

    private void Copy(Func<IReadOnlyList<ValueRowViewModel>, string> text)
    {
        if (Column is { } column && SelectedRows is { Count: > 0 } rows) _ = this.CopyAsync(column.Main, text(rows));
    }

    private void OnExportClick(object? sender, RoutedEventArgs e)
    {
        if (Column is not FileColumnViewModel { SelectedNode.Path: var path } column || SelectedRows is not { Count: > 0 } rows) return;

        // A value this file lacks has nothing to write.
        var names = rows.Where(static row => !row.IsMissing).Select(static row => row.Name).ToList();
        if (names.Count == 0) column.Main.StatusText = $"Nothing to export: {column.File.FileName} has none of the selected values";
        else _ = this.ExportAsync(column, path, () => RegFileWriter.BuildFromValues(column.File, path, names));
    }
}
