using System.Text;
using Avalonia.Controls;
using Avalonia.Interactivity;
using RegCompare.Services;
using RegCompare.ViewModels;

namespace RegCompare.Views;

/// <summary>The key tree of a file column, and its Copy and Export commands.</summary>
public partial class KeyTree : UserControl
{
    public KeyTree()
    {
        InitializeComponent();
        TreeListSelection<KeyNodeViewModel>.Attach(this, Tree);
        Tree.CopyOnCtrlC(() => (Tree.SelectedItem as KeyNodeViewModel)?.Path);
    }

    private void OnCopyPathClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is FileColumnViewModel { SelectedNode: { } node } column) _ = this.CopyAsync(column.Main, node.Path);
    }

    private void OnCopyRowClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is FileColumnViewModel { SelectedNode: { } node } column) _ = this.CopyAsync(column.Main, node.Name);
    }

    private void OnCopyBranchClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not FileColumnViewModel { SelectedNode: { } node } column) return;
        var text = new StringBuilder(node.Name).AppendLine();
        AppendChildren(text, node, "");
        _ = this.CopyAsync(column.Main, text.ToString());
    }

    /// <summary>The keys below a node, drawn as a tree.</summary>
    private static void AppendChildren(StringBuilder text, KeyNodeViewModel node, string margin)
    {
        for (var i = 0; i < node.Children.Count; i++)
        {
            var isLast = i == node.Children.Count - 1;
            text.Append(margin).Append(isLast ? "└─ " : "├─ ").AppendLine(node.Children[i].Name);
            AppendChildren(text, node.Children[i], margin + (isLast ? "   " : "│  "));
        }
    }

    private void OnExportClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not FileColumnViewModel { SelectedNode.Path: { } path, File: { } file } column) return;
        if (RegFileWriter.HasSubtree(file, path)) _ = this.ExportAsync(column, path, () => RegFileWriter.BuildFromSubtree(file, path));
        else column.Main.StatusText = $"Nothing to export: {file.FileName} has no key at {path}";
    }
}
