using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;

namespace RegCompare.ViewModels;

/// <summary>
/// A node and the ones below it. Trees are built from the top: a node is added to its parent before it
/// gets children.
/// </summary>
public abstract partial class TreeNodeViewModel<T> : ObservableObject where T : TreeNodeViewModel<T>
{
    /// <summary>How far a row is shifted for each level above it.</summary>
    public const double IndentWidth = 16;

    // Most nodes have no child: no list for them.
    private List<T>? _children;

    /// <summary>The text of the node's row.</summary>
    public abstract string Text { get; }

    public T? Parent { get; private set; }

    /// <summary>0 for a root, 1 for its children…</summary>
    public int Depth { get; private set; }

    public IReadOnlyList<T> Children => _children ?? (IReadOnlyList<T>)[];

    public bool HasChildren => _children is { Count: > 0 };

    /// <summary>The left margin of the node's row.</summary>
    public Thickness Indent => new(Depth * IndentWidth, 0, 0, 0);

    /// <summary>For a root, the rows that show its tree: they are told when a node opens or closes.</summary>
    internal TreeRows<T>? Rows { get; set; }

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    partial void OnIsExpandedChanged(bool value)
    {
        var root = (T)this;
        while (root.Parent is { } parent) root = parent;
        root.Rows?.OnExpandedChanged((T)this);
    }

    /// <summary>Add a node below this one.</summary>
    public void Add(T child)
    {
        (_children ??= []).Add(child);
        child.Parent = (T)this;
        child.Depth = Depth + 1;
    }

    /// <summary>Take out the nodes right below this one that match.</summary>
    public void RemoveChildren(Predicate<T> match) => _children?.RemoveAll(match);

    /// <summary>What a screen reader says of the row.</summary>
    public override string ToString() => Text;
}
