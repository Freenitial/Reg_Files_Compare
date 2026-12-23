using RegCompare.Models;

namespace RegCompare.ViewModels;

/// <summary>A file with results, the keys found in it below; or the only row of a search that found nothing.</summary>
public sealed class SearchResultNodeViewModel(string text) : TreeNodeViewModel<SearchResultNodeViewModel>
{
    public override string Text { get; } = text;

    /// <summary>The file, for its own row and for the keys found in it; null when nothing was found.</summary>
    public RegFile? File { get; init; }

    /// <summary>The path of the key; null for the row of a file.</summary>
    public string? KeyPath { get; init; }

    /// <summary>The names of the values that match; none when only the path of the key does.</summary>
    public IReadOnlyList<string> Values { get; init; } = [];

    public bool IsFile => File is not null && KeyPath is null;

    /// <summary>The full path of the key, or of the file on its row: for the tooltip and Copy Full Path.</summary>
    public string? Path => KeyPath ?? File?.Path;
}
