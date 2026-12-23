namespace RegCompare.Models;

/// <summary>How a key or a value of a file stands against the reference.</summary>
public enum DiffStatus
{
    /// <summary>It is one of the reference itself.</summary>
    Reference,

    /// <summary>The reference has it, not the file.</summary>
    Missing,

    /// <summary>The file has it, not the reference.</summary>
    Added,

    /// <summary>Both have it, with other data.</summary>
    Different,

    /// <summary>Both have it, with the same data.</summary>
    Identical,

    /// <summary>For a key: both have it. Its values may differ.</summary>
    Exists,

    /// <summary>Neither has it: it is not shown.</summary>
    Hidden,
}

public static class DiffStatusExtensions
{
    /// <summary>What the color of a row says, in words, for the end of a sentence; nothing for a row without one.</summary>
    public static string Spoken(this DiffStatus status) => status switch
    {
        DiffStatus.Missing => ", missing",
        DiffStatus.Added => ", added",
        DiffStatus.Different => ", different",
        _ => "",
    };
}
