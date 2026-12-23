namespace RegCompare.Services;

/// <summary>
/// Orders registry key paths as a tree lists them: level by level, each level's names without regard
/// to case (<c>A</c>, <c>A\X</c>, <c>AB</c>). A plain ordinal comparison puts <c>AB</c> before
/// <c>A\X</c> (<c>\</c> sorts after the letters), so a key whose parent has no header of its own would
/// land before that parent's siblings. Two paths are equal when the dictionaries of the files
/// (<see cref="StringComparer.OrdinalIgnoreCase"/>) take them for one key.
/// </summary>
public sealed class KeyPathComparer : IComparer<string>
{
    public static KeyPathComparer Instance { get; } = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        // Neighbors share most of their path: what is written the same is passed over in one go.
        var length = Math.Min(x.Length, y.Length);
        for (var i = x.AsSpan().CommonPrefixLength(y); i < length; i++)
        {
            var a = x[i];
            var b = y[i];
            if (a == b) continue;
            // The end of a level comes before any character of a longer name.
            if (a == '\\') return -1;
            if (b == '\\') return 1;
            // Two surrogates are one character, which may have a case.
            var start = i > 0 && char.IsLowSurrogate(a) ? i - 1 : i;
            var order = x.AsSpan(start..(i + 1)).CompareTo(y.AsSpan(start..(i + 1)), StringComparison.OrdinalIgnoreCase);
            if (order != 0) return order;
        }
        return x.Length.CompareTo(y.Length);
    }
}
