using RegCompare.Models;
using RegCompare.Services;

namespace RegCompare.ViewModels;

/// <summary>
/// A key, or a level of a key's path that is not a key of its own (it then has no status). What sets it
/// apart from the reference gives its row its look.
/// </summary>
public sealed class KeyNodeViewModel(string path, DiffStatus status = DiffStatus.Hidden, bool isChange = false, bool differs = false)
    : TreeNodeViewModel<KeyNodeViewModel>
{
    /// <summary>The full path: what the columns share when a key is selected.</summary>
    public string Path { get; } = path;

    /// <summary>The last level of the path, which the row shows.</summary>
    public string Name => field ??= Path[(Path.LastIndexOf('\\') + 1)..];

    public override string Text => Name;

    public DiffStatus Status { get; } = status;

    /// <summary>Shown in bold. In the reference, a key is so too when only one below it changed.</summary>
    public bool IsChange { get; } = isChange;

    /// <summary>Whether the key itself, or one of its own values, changed: F3 stops there.</summary>
    public bool Differs { get; } = differs;

    public bool IsAdded => Status == DiffStatus.Added;
    public bool IsMissing => Status == DiffStatus.Missing;
    public bool IsDifferent => Status == DiffStatus.Different;

    /// <summary>Whether a key is below this one, at any depth.</summary>
    public bool IsAbove(string path) => DiffEngine.IsBelow(path, Path);

    /// <summary>With what its color says.</summary>
    public override string ToString() => Name + Status.Spoken();
}
