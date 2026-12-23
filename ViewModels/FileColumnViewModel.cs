using System.Globalization;
using RegCompare.Models;
using RegCompare.Services;

namespace RegCompare.ViewModels;

/// <summary>A compared file: the tree shows its keys and those it lacks, as the filters let them.</summary>
public sealed class FileColumnViewModel : TreeColumnViewModel<KeyNodeViewModel>
{
    private readonly DiffEngine _diff;
    private readonly string _name;

    /// <summary>The place of the file in the comparison; 0 is the reference.</summary>
    private readonly int _file;

    /// <param name="main">The main window's view-model.</param>
    /// <param name="diff">The comparison.</param>
    /// <param name="file">The place of the file in it.</param>
    /// <param name="name">What the title calls the file: its name, with its folder when another compared
    /// file has the same one.</param>
    /// <param name="showYear">Whether the date has its year (the files span several).</param>
    public FileColumnViewModel(MainWindowViewModel main, DiffEngine diff, int file, string name, bool showYear) : base(main)
    {
        _diff = diff;
        _file = file;
        _name = name;
        File = diff.Files[file];
        Title = IsReference ? $"(REF) {name}" : name;
        TitleToolTip = File.Path;
        InfoText = $"{File.Modified.ToString(showYear ? "dd/MM/yyyy HH:mm" : "dd/MM HH:mm", CultureInfo.InvariantCulture)}   -   {File.DisplaySize}";
        UpdateStatusText(File, null);
        BuildTree();
    }

    public RegFile File { get; }

    public bool IsReference => _file == 0;

    public override object Identity => File.Path;

    /// <summary>
    /// Build the tree again for other filters, then select the key and the values selected in every column
    /// if they still show.
    /// </summary>
    public void Rebuild()
    {
        // The other columns keep their selection.
        Quietly(() =>
        {
            SelectedNode = null;
            BuildTree();
        });
        FollowKey();
        FollowValues();
    }

    // ---- The tree -----------------------------------------------------------------------------------

    private void BuildTree()
    {
        var onlyChanges = Main.ShowOnlyChanges && !IsReference;
        var roots = new List<KeyNodeViewModel>();
        // The node of the last key and those above it: keys come in tree order, so the next one goes under
        // one of them, or starts another root.
        var branch = new List<KeyNodeViewModel>();
        foreach (var key in _diff.Keys)
        {
            var status = _diff.StatusOf(key, _file);
            if (status == DiffStatus.Hidden || (onlyChanges && !_diff.IsBranchChanged(key, _file))) continue;

            while (branch.Count > 0 && !branch[^1].IsAbove(key.Path)) branch.RemoveAt(branch.Count - 1);
            for (var level = branch.Count == 0 ? 0 : branch[^1].Path.Length + 1; level >= 0;)
            {
                // A level that no file has as a key of its own, or the key.
                var end = key.Path.IndexOf('\\', level);
                var node = end >= 0 ? new KeyNodeViewModel(key.Path[..end]) : NodeOf(key, status);
                if (branch.Count == 0) roots.Add(node);
                else branch[^1].Add(node);
                branch.Add(node);
                level = end < 0 ? -1 : end + 1;
            }
        }

        if (Main.HideEmptyAddedNodes && !IsReference) roots.RemoveAll(IsEmptyAdded);
        var stops = new List<KeyNodeViewModel>();
        foreach (var root in roots) OpenToChanges(root, stops);
        Stops = stops;
        Rows.SetRoots(roots);
    }

    private KeyNodeViewModel NodeOf(KeyDiff key, DiffStatus status)
    {
        var changed = _diff.IsChanged(key, _file);
        // In the reference, bold also shows the way to a change further down.
        if (IsReference) return new KeyNodeViewModel(key.Path, status, _diff.IsBranchChanged(key, _file), changed);
        return new KeyNodeViewModel(key.Path, changed && status == DiffStatus.Exists ? DiffStatus.Different : status, changed, changed);
    }

    /// <summary>
    /// "Hide empty added nodes": whether an added key, or a path level that is not a key, has nothing left
    /// below it, once the ones below that are so have been taken out.
    /// </summary>
    private static bool IsEmptyAdded(KeyNodeViewModel node)
    {
        node.RemoveChildren(IsEmptyAdded);
        return !node.HasChildren && node.Status is DiffStatus.Added or DiffStatus.Hidden;
    }

    /// <summary>
    /// Open the branches that lead to a change, close the others; true when there is one here or below. The keys that
    /// changed are listed on the way, for F3.
    /// </summary>
    private static bool OpenToChanges(KeyNodeViewModel node, List<KeyNodeViewModel> stops)
    {
        if (node.Differs) stops.Add(node);
        var below = false;
        foreach (var child in node.Children) below |= OpenToChanges(child, stops);
        node.IsExpanded = below;
        return below || node.IsChange;
    }

    /// <summary>The node of a key, or null when the tree does not show it.</summary>
    public KeyNodeViewModel? NodeAt(string path)
    {
        var level = Rows.Roots;
        while (level.FirstOrDefault(node => node.IsAbove(path) || node.Path.Equals(path, StringComparison.OrdinalIgnoreCase)) is { } node)
        {
            if (node.Path.Length == path.Length) return node;
            level = node.Children;
        }
        return null;
    }

    // ---- The selection --------------------------------------------------------------------------------

    public override string? KeyPath => SelectedNode?.Path;

    protected override void OnNodePicked(KeyNodeViewModel? node)
    {
        ShowKey(node, node?.Path);
        Main.OnColumnKeySelected(this, node?.Path);
    }

    public override void FollowKey()
    {
        var path = Main.SelectedKeyPath;
        var node = path is { Length: > 0 } ? NodeAt(path) : null;
        for (var above = node?.Parent; above is not null; above = above.Parent) above.IsExpanded = true;
        Quietly(() => SelectedNode = node);
        ShowKey(node, path);
    }

    /// <summary>
    /// List the values of a node of the tree: those this file has, and those it lacks, as the filter lets them.
    /// The counter is that of the selected key in the file, even when the tree does not show it.
    /// </summary>
    private void ShowKey(KeyNodeViewModel? node, string? selected)
    {
        var key = selected is null ? null : _diff.Find(selected);
        _key = node is null ? null : key;
        ShowValues(_key is null ? [] : RowsOf(_key), selected is null ? "" : WhyEmpty(key, node is not null));
        IsKeyMissing = key is not null && key[_file] is null && key[0] is not null;
        UpdateStatusText(File, selected);
    }

    /// <summary>The key whose values the grid shows; null for a level of a path that no file has as a key.</summary>
    private KeyDiff? _key;

    /// <summary>Why the grid lists no value of the selected key.</summary>
    private string WhyEmpty(KeyDiff? key, bool shown)
    {
        if (key is not null && key[_file] is null) return "Key not in this file";
        if (key is not null && key[0] is null && !shown) return "Key hidden by “Hide empty added nodes”";
        return key?[_file] is { Count: > 0 } ? "Same values as the reference" : "No value in this key";
    }

    private IEnumerable<ValueRowViewModel> RowsOf(KeyDiff key)
    {
        // A key the file lacks shows no value: its struck through name says it all.
        if (key[_file] is not { } values) yield break;
        foreach (var name in _diff.ValueNames(key))
        {
            var status = _diff.StatusOf(key, name, _file);
            var changed = _diff.IsChanged(key, name, _file);
            if (status == DiffStatus.Hidden || (!changed && !IsReference && Main.ShowOnlyChanges)) continue;
            yield return new ValueRowViewModel(name, values.GetValueOrDefault(name), File, status, changed);
        }
    }

    // ---- F3 ---------------------------------------------------------------------------------------------

    // By its path: the selected key may be one that this tree does not show.
    protected override (int Before, int After) StopsAround()
    {
        if (Main.SelectedKeyPath is not { } path) return (Stops.Count - 1, 0);
        var order = Stops.Select(stop => KeyPathComparer.Instance.Compare(stop.Path, path)).ToList();
        return (order.FindLastIndex(static order => order < 0), order.FindIndex(static order => order > 0));
    }

    protected override bool IsStop(ValueRowViewModel row) => _key is { } key && _diff.DiffersInKey(key, row.Name, _file);

    protected override (string Name, string Where) StopWords => ("Difference", $"in {_name}");
}
