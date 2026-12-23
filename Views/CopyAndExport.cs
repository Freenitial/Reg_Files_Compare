using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using RegCompare.Services;
using RegCompare.ViewModels;

namespace RegCompare.Views;

/// <summary>What the menus of the columns do: put a text on the clipboard, write a .reg file.</summary>
internal static class CopyAndExport
{
    /// <summary>Copy a text; when another program holds the clipboard, the status bar says so.</summary>
    public static async Task CopyAsync(this Control view, MainWindowViewModel main, string text)
    {
        if (TopLevel.GetTopLevel(view)?.Clipboard is not { } clipboard) return;
        try
        {
            await clipboard.SetTextAsync(text);
        }
        catch (Exception ex)
        {
            main.StatusText = $"The clipboard could not be written: {ex.Message}";
        }
    }

    /// <summary>Make Ctrl+C copy a text while a list of a column has the focus, if there is one to copy then.</summary>
    public static void CopyOnCtrlC(this ListBox list, Func<string?> text) => list.KeyDown += (_, e) =>
    {
        if (e.Key != Key.C || e.KeyModifiers != KeyModifiers.Control) return;
        if (list.DataContext is not ColumnViewModelBase { Main: var main } || text() is not { } copied) return;
        e.Handled = true;
        _ = list.CopyAsync(main, copied);
    };

    /// <summary>
    /// Build an export in the format of the column's file, ask where to save it, then write it. The status bar
    /// says where it went, or why it could not be written (no write access, a full disk, a character that the
    /// ANSI code page of a REGEDIT4 file does not have).
    /// </summary>
    public static async Task ExportAsync(this Control view, FileColumnViewModel column, string keyPath, Func<string> build)
    {
        var (main, file) = (column.Main, column.File);
        try
        {
            // First, off the UI thread: what cannot be written fails before the dialog.
            var content = await Task.Run(() => RegFileWriter.Encode(file, build()));
            if (await PickFileAsync(view, NameFor(keyPath)) is not { } path) return;
            await File.WriteAllBytesAsync(path, content);
            main.StatusText = $"Exported to {path}";
        }
        catch (Exception ex)
        {
            main.StatusText = $"The export failed: {ex.Message}";
        }
    }

    private static async Task<string?> PickFileAsync(Control view, string name)
    {
        if (TopLevel.GetTopLevel(view) is not { } window) return null;
        var file = await window.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export to .reg file",
            SuggestedFileName = name,
            DefaultExtension = "reg",
            FileTypeChoices = [new FilePickerFileType("Registry file") { Patterns = ["*.reg"] }],
        });
        return file?.TryGetLocalPath();
    }

    /// <summary>The last level of a key's path, as a file name.</summary>
    private static string NameFor(string keyPath)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return string.Concat(keyPath[(keyPath.LastIndexOf('\\') + 1)..].Select(c => invalid.Contains(c) ? '_' : c)) + ".reg";
    }
}
