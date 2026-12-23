using Avalonia.Controls;
using Avalonia.Interactivity;
using RegCompare.ViewModels;

namespace RegCompare.Views;

/// <summary>The results of a search column.</summary>
public partial class ResultsTree : UserControl
{
    public ResultsTree()
    {
        InitializeComponent();
        TreeListSelection<SearchResultNodeViewModel>.Attach(this, Tree);
        Tree.CopyOnCtrlC(() => (Tree.SelectedItem as SearchResultNodeViewModel)?.Path);
    }

    private void OnCopyPathClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is SearchColumnViewModel { SelectedNode.Path: { } path } column) _ = this.CopyAsync(column.Main, path);
    }
}
