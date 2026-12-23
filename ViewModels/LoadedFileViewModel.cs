using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RegCompare.Models;

namespace RegCompare.ViewModels;

/// <summary>A file of the list at the top of the window: its box, its X and its names.</summary>
public sealed partial class LoadedFileViewModel(MainWindowViewModel main, RegFile file) : ViewModelBase
{
    public RegFile File { get; } = file;

    /// <summary>Whether it is compared.</summary>
    [ObservableProperty]
    public partial bool IsChecked { get; set; } = true;

    /// <summary>The name in the list: the file name, or the full path when the files come from several folders.</summary>
    [ObservableProperty]
    public partial string DisplayName { get; set; } = file.FileName;

    /// <summary>The file name, with its folder's name when another loaded file has the same name (the
    /// Reference list, where a full path would not fit).</summary>
    [ObservableProperty]
    public partial string ShortName { get; set; } = file.FileName;

    partial void OnIsCheckedChanged(bool value) => main.OnFileTicked();

    [RelayCommand]
    private void Remove() => main.RemoveLoadedFile(this);

    /// <summary>What a screen reader says of it, and what the keyboard looks for in the Reference list.</summary>
    public override string ToString() => ShortName;
}
