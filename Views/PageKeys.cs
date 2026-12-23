using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Selection;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace RegCompare.Views;

/// <summary>
/// Page Up and Page Down move the selected row of a list by a page, as the other keys move it: by itself, the list
/// would scroll and leave the selection behind. With Shift, a grid of values selects the rows on the way too.
/// </summary>
internal static class PageKeys
{
    public static void Attach(ListBox list) =>
        list.AddHandler(InputElement.KeyDownEvent, (_, e) => OnKeyDown(list, e), RoutingStrategies.Tunnel);

    private static void OnKeyDown(ListBox list, KeyEventArgs e)
    {
        if (e.Key is not (Key.PageUp or Key.PageDown) || list.ItemCount == 0) return;
        var extend = e.KeyModifiers == KeyModifiers.Shift && list.SelectionMode.HasFlag(SelectionMode.Multiple);
        if (e.KeyModifiers != KeyModifiers.None && !extend) return;

        var from = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { } row ? list.IndexFromContainer(row) : list.SelectedIndex;
        var rowHeight = list.ContainerFromIndex(Math.Max(0, from))?.Bounds.Height is > 0 and var height ? height : 20;
        var page = Math.Max(1, (int)((list.Scroll?.Viewport.Height ?? list.Bounds.Height) / rowHeight) - 1);
        var to = Math.Clamp(from + (e.Key == Key.PageDown ? page : -page), 0, list.ItemCount - 1);

        using (list.Selection.BatchUpdate())
        {
            list.Selection.Clear();
            if (extend) list.Selection.SelectRange(list.Selection.AnchorIndex, to);
            else list.Selection.Select(to);
        }
        list.ScrollIntoView(to);
        list.ContainerFromIndex(to)?.Focus();
        e.Handled = true;
    }
}
