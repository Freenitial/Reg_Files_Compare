using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using RegCompare.Services;

namespace RegCompare.ViewModels;

/// <summary>
/// A tree shown as a flat list: the rows of the nodes whose parents are all open, in depth-first order. A
/// virtualized ListBox then creates a control only for the rows on screen, where a TreeView creates one for
/// every visible node (seconds, then minutes, for keys with thousands of subkeys). A node that opens or closes
/// adds or removes the rows below it in one change (Avalonia takes changes of several rows).
/// </summary>
public sealed class TreeRows<T> : ObservableCollection<T> where T : TreeNodeViewModel<T>
{
    /// <summary>What a row takes besides its indentation and text: the item's padding, the arrow, a margin.</summary>
    private const double RowChrome = 2 + 18 + 8 + 6;

    /// <summary>Many nodes are opening or closing: the rows are listed again once, at the end.</summary>
    private bool _relisting;

    /// <summary>Below zero while not measured.</summary>
    private double _widest = -1;

    /// <summary>The roots of the tree.</summary>
    public IReadOnlyList<T> Roots { get; private set; } = [];

    /// <summary>
    /// The width of the widest row (indentation, arrow, text). The list is kept that wide whatever rows are
    /// on screen: its horizontal scrolling does not change while it scrolls up and down. Measured when it
    /// is first asked for (on the UI thread), then kept up to date.
    /// </summary>
    public double Widest
    {
        get
        {
            if (_widest < 0) _widest = WidthOf(Items);
            return _widest;
        }
    }

    private static double WidthOf(IEnumerable<T> rows) =>
        rows.Select(static row => RowChrome + row.Depth * TreeNodeViewModel<T>.IndentWidth + TextWidth.Estimate(row.Text)).DefaultIfEmpty().Max();

    private void SetWidest(double width)
    {
        _widest = width;
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Widest)));
    }

    /// <summary>Show another tree.</summary>
    public void SetRoots(IReadOnlyList<T> roots)
    {
        foreach (var root in Roots) root.Rows = null;
        Roots = roots;
        foreach (var root in Roots) root.Rows = this;
        Relist();
    }

    /// <summary>Open or close every node.</summary>
    public void ExpandAll(bool expanded)
    {
        _relisting = true;
        try
        {
            foreach (var root in Roots) ExpandBranch(root, expanded);
        }
        finally { _relisting = false; }
        Relist();
    }

    private static void ExpandBranch(T node, bool expanded)
    {
        if (!node.HasChildren) return;
        node.IsExpanded = expanded;
        foreach (var child in node.Children) ExpandBranch(child, expanded);
    }

    /// <summary>List the visible rows again, from the roots.</summary>
    private void Relist()
    {
        CheckReentrancy();
        var rows = (List<T>)Items;
        rows.Clear();
        foreach (var root in Roots) AddVisible(root, rows);
        RaiseCountChanged();
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
        if (_widest >= 0) SetWidest(-1);
    }

    private static void AddVisible(T node, List<T> rows)
    {
        rows.Add(node);
        if (!node.IsExpanded) return;
        foreach (var child in node.Children) AddVisible(child, rows);
    }

    /// <summary>A node opened or closed: show or hide the rows below it.</summary>
    internal void OnExpandedChanged(T node)
    {
        if (_relisting || !node.HasChildren) return;
        var index = IndexOf(node);
        // Under a closed parent: nothing shows yet; the node's state counts when the parent opens.
        if (index < 0) return;

        CheckReentrancy();
        var rows = (List<T>)Items;
        var first = index + 1;
        if (node.IsExpanded)
        {
            var added = new List<T>();
            foreach (var child in node.Children) AddVisible(child, added);
            rows.InsertRange(first, added);
            RaiseCountChanged();
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Add, added, first));
            if (_widest >= 0 && WidthOf(added) is var width && width > _widest) SetWidest(width);
        }
        else
        {
            var end = first;
            while (end < rows.Count && rows[end].Depth > node.Depth) end++;
            if (end == first) return;
            var removed = rows[first..end];
            rows.RemoveRange(first, removed.Count);
            RaiseCountChanged();
            OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Remove, removed, first));
            // Measured again only when the widest row went with them.
            if (_widest >= 0 && WidthOf(removed) >= _widest) SetWidest(-1);
        }
    }

    private void RaiseCountChanged()
    {
        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
    }
}
