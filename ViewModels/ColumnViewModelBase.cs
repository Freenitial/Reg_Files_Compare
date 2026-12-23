using System.Collections.ObjectModel;
using Avalonia.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RegCompare.Models;
using RegCompare.Services;

namespace RegCompare.ViewModels;

/// <summary>A column: its header, its width, its values grid and the counters under its tree.</summary>
public abstract partial class ColumnViewModelBase(MainWindowViewModel main) : ViewModelBase
{
    /// <summary>What the columns share: the selection, the widths of the Name and Type columns, the status bar.</summary>
    public MainWindowViewModel Main { get; } = main;

    public string Title { get; protected init; } = "";

    /// <summary>The tooltip of the title: the full path of a file column's file.</summary>
    public string? TitleToolTip { get; protected init; }

    /// <summary>The line under the title.</summary>
    public string InfoText { get; protected init; } = "";

    /// <summary>A search column: its header has a color of its own.</summary>
    public virtual bool IsSearch => false;

    /// <summary>What tells the column from the others, from one comparison to the next.</summary>
    public virtual object Identity => this;

    [ObservableProperty]
    public partial double ColumnWidth { get; set; } = 350;

    /// <summary>The counters under the tree.</summary>
    [ObservableProperty]
    public partial string StatusText { get; private set; } = "";

    /// <summary>Count the keys and values of a file, and the values it has under a key.</summary>
    protected void UpdateStatusText(RegFile? file, string? keyPath)
    {
        var inKey = keyPath is null ? 0 : file?.Data.GetValueOrDefault(keyPath)?.Count ?? 0;
        StatusText = $"Keys: {file?.Data.Count ?? 0}   |   Values: {file?.ValueCount ?? 0}   |   Values in selected key: {inKey}";
    }

    // ---- The values grid ----------------------------------------------------------------------------

    /// <summary>The room around a datum in its cell: the cell's padding, and a little slack.</summary>
    private const double DataCellPadding = 14;

    public ObservableCollection<ValueRowViewModel> ValueRows { get; } = [];

    /// <summary>
    /// The width of the Data column: its widest datum. The grid only creates the rows on screen (a key may
    /// hold thousands of values): it cannot size that column from them all.
    /// </summary>
    [ObservableProperty]
    public partial GridLength DataColumnWidth { get; private set; } = new(0);

    /// <summary>The selected rows, the last one picked at the end.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<ValueRowViewModel> SelectedValueRows { get; set; } = [];

    /// <summary>Why the grid is empty, in a few words; nothing when it is not, or when no key is selected.</summary>
    [ObservableProperty]
    public partial string EmptyText { get; private set; } = "";

    /// <summary>The grid is empty because the file lacks a key of the reference: that is a difference.</summary>
    [ObservableProperty]
    public partial bool IsKeyMissing { get; protected set; }

    /// <summary>Fill the values grid. The selection it loses is not told to the other columns.</summary>
    /// <param name="rows">The values.</param>
    /// <param name="ifEmpty">What the grid says without any.</param>
    protected void ShowValues(IEnumerable<ValueRowViewModel> rows, string ifEmpty)
    {
        Quietly(() =>
        {
            SelectedValueRows = [];
            ValueRows.Clear();
            foreach (var row in rows) ValueRows.Add(row);
        });
        EmptyText = ValueRows.Count == 0 ? ifEmpty : "";
        DataColumnWidth = new GridLength(Math.Ceiling(TextWidth.Widest(ValueRows.Select(static row => row.ShownValue))) + DataCellPadding);
    }

    // ---- The selection the columns share --------------------------------------------------------------

    /// <summary>The column is following a selection made elsewhere: it does not send it back.</summary>
    protected bool IsFollowing { get; private set; }

    /// <summary>Change the selection without telling the other columns.</summary>
    protected void Quietly(Action change)
    {
        var before = IsFollowing;
        IsFollowing = true;
        try { change(); }
        finally { IsFollowing = before; }
    }

    /// <summary>Select the key selected in every column, and its values in the grid.</summary>
    public virtual void FollowKey() { }

    /// <summary>Select the values selected in every column, those that this one lists.</summary>
    public virtual void FollowValues()
    {
        var rows = ValueRows.ToDictionary(static row => row.Name, StringComparer.OrdinalIgnoreCase);
        var selected = Main.SelectedValueNames.Select(name => rows.GetValueOrDefault(name)).OfType<ValueRowViewModel>().ToList();
        Quietly(() => SelectedValueRows = selected);
    }

    partial void OnSelectedValueRowsChanged(IReadOnlyList<ValueRowViewModel> value)
    {
        if (!IsFollowing) OnValuesPicked(value);
    }

    /// <summary>The user selected rows of the grid, or none.</summary>
    protected virtual void OnValuesPicked(IReadOnlyList<ValueRowViewModel> rows) =>
        Main.OnColumnValuesSelected(this, rows.Select(static row => row.Name).ToList());

    /// <summary>
    /// F3 and Shift+F3: select the next stop of the column, or the one before, here and in the other columns. The
    /// stops of a file are what differs, those of a search what it found: a value, or a key alone. Gives what the
    /// status bar says of it.
    /// </summary>
    public abstract string GoToNext(bool forward);

    /// <summary>The X of the header.</summary>
    [RelayCommand]
    private void RemoveColumn() => Main.RemoveColumn(this);

    // ---- Registry Editor ------------------------------------------------------------------------------

    /// <summary>The path of the key selected in this column, whose values the grid shows; null for none.</summary>
    public abstract string? KeyPath { get; }

    /// <summary>
    /// Show the key in Registry Editor, for the key itself as for one of its values: it cannot be told which value to
    /// select. The status bar says where it opened (this computer may lack the key), or why it did not (the UAC
    /// prompt was refused).
    /// </summary>
    [RelayCommand]
    private async Task ShowInRegistryEditorAsync()
    {
        if (KeyPath is not { } path) return;
        try
        {
            // Off the UI thread: the UAC prompt waits for its answer.
            var shown = await Task.Run(() => RegistryEditor.Show(path));
            Main.StatusText = shown is null ? $"Not a key of the registry: {path}"
                : path.EndsWith(shown, StringComparison.Ordinal) ? $"Registry Editor opened at {shown}"
                : $"Not in the registry of this computer: {path}   |   Registry Editor opened at {shown}";
        }
        catch (Exception ex)
        {
            Main.StatusText = $"Registry Editor could not be opened: {ex.Message}";
        }
    }
}

/// <summary>A column with its tree.</summary>
public abstract partial class TreeColumnViewModel<T>(MainWindowViewModel main) : ColumnViewModelBase(main) where T : TreeNodeViewModel<T>
{
    /// <summary>The visible rows of the tree.</summary>
    public TreeRows<T> Rows { get; } = [];

    /// <summary>The selected node; it stays selected while a closed branch hides its row.</summary>
    [ObservableProperty]
    public partial T? SelectedNode { get; set; }

    partial void OnSelectedNodeChanged(T? value)
    {
        if (!IsFollowing) OnNodePicked(value);
    }

    /// <summary>The user selected a row of the tree.</summary>
    protected abstract void OnNodePicked(T? node);

    // ---- F3 -------------------------------------------------------------------------------------------

    /// <summary>The keys with a stop, in the order of the tree.</summary>
    protected List<T> Stops { get; set; } = [];

    /// <summary>The places in <see cref="Stops"/> right before and right after the selected key.</summary>
    protected abstract (int Before, int After) StopsAround();

    /// <summary>Whether a row of the grid is a stop. A key without any is one by itself.</summary>
    protected abstract bool IsStop(ValueRowViewModel row);

    /// <summary>What a stop is, and where: "Difference", "in this.reg".</summary>
    protected abstract (string Name, string Where) StopWords { get; }

    public override string GoToNext(bool forward)
    {
        var (name, where) = StopWords;
        // In the grid first, from the selected row on.
        var rows = RowsToStopAt();
        var from = SelectedValueRows is [.., var last] ? ValueRows.IndexOf(last) : forward ? -1 : 0;
        var to = forward ? rows.FindIndex(row => row > from) : rows.FindLastIndex(row => row < from);
        if (to < 0)
        {
            // Then in the next key.
            var (before, after) = StopsAround();
            if ((forward ? after : before) is var place && (place < 0 || place >= Stops.Count))
            {
                name = name.ToLowerInvariant();
                return Stops.Count == 0 ? $"No {name} {where}" : $"No other {name} {(forward ? "below" : "above")}";
            }
            for (var above = Stops[place].Parent; above is not null; above = above.Parent) above.IsExpanded = true;
            SelectedNode = Stops[place];
            rows = RowsToStopAt();
            to = forward ? 0 : rows.Count - 1;
        }
        if (rows.Count > 0) SelectedValueRows = [ValueRows[rows[to]]];
        return $"{name} {Stops.IndexOf(SelectedNode!) + 1} of {Stops.Count} {where}{(rows.Count > 1 ? $"   |   value {to + 1} of {rows.Count}" : "")}";
    }

    private List<int> RowsToStopAt() => Enumerable.Range(0, ValueRows.Count).Where(row => IsStop(ValueRows[row])).ToList();
}
