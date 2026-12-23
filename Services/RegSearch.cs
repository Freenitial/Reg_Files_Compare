using RegCompare.Models;

namespace RegCompare.Services;

/// <summary>Searches the key paths, the value names and the data of a file.</summary>
public static class RegSearch
{
    /// <summary>A key that matches, with the names of its values that do (none: its path alone matches).</summary>
    public sealed record Match(string KeyPath, IReadOnlyList<string> Values);

    /// <summary>
    /// The keys of <paramref name="file"/> whose path, or the name or data of one of whose values,
    /// contains <paramref name="term"/>, whatever the case. Names and data are read as the grids show them
    /// (<c>(Default)</c>, decoded text). Keys come in tree order, values in alphabetical order.
    /// </summary>
    public static List<Match> Find(RegFile file, string term)
    {
        var found = new List<Match>();
        foreach (var (path, values) in file.Data)
        {
            List<string>? names = null;
            foreach (var (name, raw) in values)
            {
                if (Contains(RegTypeFormatter.GetDisplayName(name)) || Contains(RegTypeFormatter.GetDisplayValue(raw, file.IsRegedit4, file.LfLines)))
                    (names ??= []).Add(name);
            }
            names?.Sort(StringComparer.OrdinalIgnoreCase);
            if (names is not null || Contains(path)) found.Add(new Match(path, names ?? []));
        }
        found.Sort(static (a, b) => KeyPathComparer.Instance.Compare(a.KeyPath, b.KeyPath));
        return found;

        bool Contains(string text) => text.Contains(term, StringComparison.OrdinalIgnoreCase);
    }
}
