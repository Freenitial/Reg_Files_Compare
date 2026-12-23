using RegCompare.Models;
using RegCompare.Services;

namespace RegCompare.ViewModels;

/// <summary>
/// The results of a search, as they were when it was made: nothing updates them. A result selected here is
/// selected in the file columns, and the grid shows its values that match (all of them when only its path
/// does).
/// </summary>
public sealed class SearchColumnViewModel : TreeColumnViewModel<SearchResultNodeViewModel>
{
    /// <summary>A file searched, the name it is shown by, and what was found in it.</summary>
    public sealed record FileResults(RegFile File, string Name, IReadOnlyList<RegSearch.Match> Matches);

    private readonly string _term;

    public SearchColumnViewModel(MainWindowViewModel main, string term, IReadOnlyList<FileResults> results) : base(main)
    {
        _term = term;
        Title = $"Search: {term}";

        // Only the files with results are kept: one removed from the list meanwhile does not stay in memory.
        var roots = new List<SearchResultNodeViewModel>();
        foreach (var (file, name, matches) in results)
        {
            if (matches.Count == 0) continue;
            var root = new SearchResultNodeViewModel(name) { File = file, IsExpanded = true };
            foreach (var match in matches) root.Add(new SearchResultNodeViewModel(match.KeyPath) { File = file, KeyPath = match.KeyPath, Values = match.Values });
            roots.Add(root);
        }

        Stops = [.. roots.SelectMany(static root => root.Children)];
        InfoText = Stops.Count == 0 ? "No match" : $"{Count(Stops.Count, "key")} in {Count(roots.Count, "file")}";
        Rows.SetRoots(roots.Count > 0 ? roots : [new SearchResultNodeViewModel("(no results)")]);
        UpdateStatusText(null, null);

        static string Count(int count, string what) => count == 1 ? $"1 {what}" : $"{count} {what}s";
    }

    public override bool IsSearch => true;

    public override string? KeyPath => SelectedNode?.KeyPath;

    protected override void OnNodePicked(SearchResultNodeViewModel? node)
    {
        ShowValues(RowsOf(node), node?.KeyPath is null ? "" : "No value in this key");
        UpdateStatusText(node?.File, node?.KeyPath);
        // The row of a file is no key: the other columns keep theirs.
        if (node?.KeyPath is not { } path) return;
        Main.OnColumnKeySelected(this, path);
        // They show the value found too, the first one of several.
        SelectedValueRows = [.. ValueRows.Where(IsStop).Take(1)];
    }

    // ---- F3 -------------------------------------------------------------------------------------------

    protected override (int Before, int After) StopsAround()
    {
        if (SelectedNode is not { } node) return (Stops.Count - 1, 0);
        // From the row of a file, the results in it are the next ones.
        var place = Stops.IndexOf(node.IsFile ? node.Children[0] : node);
        return (place - 1, node.IsFile ? place : place + 1);
    }

    // The grid shows the values found, or all of them when only the path of the key was.
    protected override bool IsStop(ValueRowViewModel row) => SelectedNode is { Values.Count: > 0 };

    protected override (string Name, string Where) StopWords => ("Result", $"for {_term}");

    private static IEnumerable<ValueRowViewModel> RowsOf(SearchResultNodeViewModel? node)
    {
        if (node is not { File: { } file, KeyPath: { } path }) return [];
        var values = file.Data[path];
        IEnumerable<string> names = node.Values.Count > 0 ? node.Values : values.Keys.Order(StringComparer.OrdinalIgnoreCase);
        return names.Select(name => new ValueRowViewModel(name, values[name], file));
    }

    /// <summary>Whether the grid shows the values of the key selected in every column.</summary>
    private bool ShowsSelectedKey => KeyPath is { } path && path.Equals(Main.SelectedKeyPath, StringComparison.OrdinalIgnoreCase);

    /// <summary>The values selected elsewhere belong to the key selected elsewhere: followed only when it is the one shown here.</summary>
    public override void FollowValues()
    {
        if (ShowsSelectedKey) base.FollowValues();
        else Quietly(() => SelectedValueRows = []);
    }

    /// <summary>A value picked here belongs to the key shown here: the other columns go to that key first.</summary>
    protected override void OnValuesPicked(IReadOnlyList<ValueRowViewModel> rows)
    {
        if (rows.Count > 0 && !ShowsSelectedKey) Main.OnColumnKeySelected(this, KeyPath);
        base.OnValuesPicked(rows);
    }
}
