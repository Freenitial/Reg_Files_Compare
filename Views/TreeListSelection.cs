using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RegCompare.ViewModels;

namespace RegCompare.Views;

/// <summary>
/// The column owns the selected node; the list only shows it. A row the user picks (a click, the arrow keys)
/// becomes the selected node; a node selected elsewhere is selected in the list once its row shows, and
/// stays selected, hidden, while a closed branch hides it. Right and Left open and close a node, or go to its
/// first child or its parent; a double-click opens or closes it.
/// </summary>
internal sealed class TreeListSelection<T> where T : TreeNodeViewModel<T>
{
    private readonly ListBox _list;
    private TreeColumnViewModel<T>? _column;
    private bool _syncing;
    private bool _syncPosted;

    private TreeListSelection(ListBox list)
    {
        _list = list;
        list.SelectionChanged += OnSelectionChanged;
        // Before the list: its own key handling takes Right and Left.
        list.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        PageKeys.Attach(list);
        list.DoubleTapped += OnDoubleTapped;
    }

    /// <summary>Tie a list to the column a view shows, for as long as it shows it.</summary>
    public static void Attach(Control view, ListBox list)
    {
        var selection = new TreeListSelection<T>(list);
        view.DataContextChanged += (_, _) => { if (view.IsAttachedToVisualTree()) selection.Follow(view.DataContext as TreeColumnViewModel<T>); };
        view.AttachedToVisualTree += (_, _) => selection.Follow(view.DataContext as TreeColumnViewModel<T>);
        view.DetachedFromVisualTree += (_, _) => selection.Follow(null);
    }

    private void Follow(TreeColumnViewModel<T>? column)
    {
        if (_column is not null)
        {
            _column.PropertyChanged -= OnColumnChanged;
            _column.Rows.CollectionChanged -= OnRowsChanged;
        }
        _column = column;
        if (_column is not null)
        {
            _column.PropertyChanged += OnColumnChanged;
            _column.Rows.CollectionChanged += OnRowsChanged;
        }
        Sync();
    }

    private void OnColumnChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TreeColumnViewModel<>.SelectedNode)) Sync();
    }

    // Rows shown or hidden: the selected node may have come back into view.
    private void OnRowsChanged(object? sender, NotifyCollectionChangedEventArgs e) => PostSync();

    /// <summary>Select again once the list has taken a change in.</summary>
    private void PostSync()
    {
        if (_syncPosted) return;
        _syncPosted = true;
        Dispatcher.UIThread.Post(() =>
        {
            _syncPosted = false;
            Sync();
        }, DispatcherPriority.Background);
    }

    /// <summary>Whether the row of a node shows.</summary>
    private static bool Shows(T node)
    {
        for (var above = node.Parent; above is not null; above = above.Parent)
        {
            if (!above.IsExpanded) return false;
        }
        return true;
    }

    /// <summary>Select the column's node in the list, or nothing when its row is hidden.</summary>
    private void Sync()
    {
        var node = _column?.SelectedNode is { } selected && Shows(selected) ? selected : null;
        if (ReferenceEquals(_list.SelectedItem, node)) return;
        _syncing = true;
        try { _list.SelectedItem = node; }
        finally { _syncing = false; }
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_syncing || _column is null) return;
        if (e.AddedItems is [T node, ..]) _column.SelectedNode = node;
        // Rows hidden with a closed branch clear the list's selection, not the column's; so does a Ctrl+click
        // on the selected row: it is selected again, as in a tree.
        else if (_list.SelectedItem is null) PostSync();
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_column?.SelectedNode is not { } node || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Left or Key.Right)) return;
        if (!Shows(node))
        {
            // Hidden: the arrows first go to the closed branch, rather than act on a row nobody sees.
            while (!Shows(node)) node = node.Parent!;
            MoveTo(node);
        }
        else if (e.Key == Key.Right)
        {
            if (!node.HasChildren) return;
            if (node.IsExpanded) MoveTo(node.Children[0]);
            else node.IsExpanded = true;
        }
        else if (node is { IsExpanded: true, HasChildren: true }) node.IsExpanded = false;
        else if (node.Parent is { } parent) MoveTo(parent);
        e.Handled = true;
    }

    /// <summary>Select a node, show its row and give it the focus: Up and Down go on from there.</summary>
    private void MoveTo(T node)
    {
        _column!.SelectedNode = node;
        _list.ScrollIntoView(node);
        _list.ContainerFromItem(node)?.Focus();
    }

    // On the arrow of a row, the first click has already opened or closed it.
    private static void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Avalonia.Visual source
            && source.FindAncestorOfType<ToggleButton>(includeSelf: true) is null
            && source.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext is T { HasChildren: true } node)
            node.IsExpanded = !node.IsExpanded;
    }
}
