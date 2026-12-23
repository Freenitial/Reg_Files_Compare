using RegCompare.Models;
using RegCompare.Services;

namespace RegCompare.ViewModels;

/// <summary>A value: its name, its type and its data as the grid shows them, and how it stands against the reference.</summary>
public sealed class ValueRowViewModel
{
    /// <summary>The longest data the grid draws whole: a large binary value (hundreds of KB) is cut there, so
    /// that drawing and sizing its row take no time. Copies and searches take the whole data.</summary>
    public const int MaxShownLength = 2000;

    /// <param name="name">The name as the file writes it; empty for the default value.</param>
    /// <param name="raw">The data as the file writes it; null for a value the file does not have.</param>
    /// <param name="file">The file it comes from.</param>
    /// <param name="status">How it stands against the reference.</param>
    /// <param name="isChange">Whether it is shown in bold.</param>
    public ValueRowViewModel(string name, string? raw, RegFile file, DiffStatus status = DiffStatus.Identical, bool isChange = false)
    {
        Name = name;
        Status = status;
        IsChange = isChange;
        if (raw is null) return;
        Type = RegTypeFormatter.GetTypeName(RegTypeFormatter.InferType(raw));
        DisplayValue = RegTypeFormatter.GetDisplayValue(raw, file.IsRegedit4, file.LfLines);
    }

    public string Name { get; }
    public string Type { get; } = "";
    public string DisplayValue { get; } = "";
    public DiffStatus Status { get; }

    /// <summary>Shown in bold.</summary>
    public bool IsChange { get; }

    public bool IsAdded => Status == DiffStatus.Added;
    public bool IsMissing => Status == DiffStatus.Missing;
    public bool IsDifferent => Status == DiffStatus.Different;

    public string DisplayName => RegTypeFormatter.GetDisplayName(Name);

    /// <summary>The data as the grid draws it.</summary>
    public string ShownValue => DisplayValue.Length > MaxShownLength ? $"{DisplayValue.AsSpan(0, MaxShownLength)} …" : DisplayValue;

    /// <summary>What a screen reader says of the row, with what its color says.</summary>
    public override string ToString() => $"{DisplayName}, {Type}, {ShownValue}{Status.Spoken()}";
}
