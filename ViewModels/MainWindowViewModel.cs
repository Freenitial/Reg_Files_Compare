using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RegCompare.Models;
using RegCompare.Services;

namespace RegCompare.ViewModels;

/// <summary>
/// The main window: the loaded files, the columns, and what the columns share, the selected key and values
/// among other things.
/// </summary>
/// <remarks>
/// Once a comparison of two files or more has been made, the display follows the file list
/// (<see cref="_following"/>): ticking or unticking a file, choosing a reference, adding or removing
/// files compares again, until the list is emptied.
/// </remarks>
public sealed partial class MainWindowViewModel : ViewModelBase
{
    // ---- What the window shows ----------------------------------------------------------------------

    /// <summary>The files of the list, ticked or not.</summary>
    public ObservableCollection<LoadedFileViewModel> LoadedFiles { get; } = [];

    /// <summary>The columns: those of the compared files, the reference first, then those of the searches.</summary>
    public ObservableCollection<ColumnViewModelBase> Columns { get; } = [];

    private IEnumerable<FileColumnViewModel> FileColumns => Columns.OfType<FileColumnViewModel>();

    /// <summary>The file the others are compared with.</summary>
    [ObservableProperty]
    public partial LoadedFileViewModel? ReferenceFile { get; set; }

    [ObservableProperty]
    public partial bool ShowOnlyChanges { get; set; } = true;

    [ObservableProperty]
    public partial bool HideEmptyAddedNodes { get; set; }

    /// <summary>The dark theme, which the application starts with (App.axaml), or the light one.</summary>
    [ObservableProperty]
    public partial bool IsDark { get; set; } = true;

    [ObservableProperty]
    public partial string SearchTerm { get; set; } = "";

    /// <summary>The status bar.</summary>
    [ObservableProperty]
    public partial string StatusText { get; set; } = NothingCompared;

    private const string NothingCompared = "Compared files = 0";

    [ObservableProperty]
    public partial bool IsComparing { get; private set; }

    /// <summary>How far the comparison is, from 0 to 1: a bar fills the background of the file list.</summary>
    [ObservableProperty]
    public partial double ComparisonProgress { get; private set; }

    /// <summary>The widths of the Name and Type columns of the values grids: every column has the same.</summary>
    [ObservableProperty]
    public partial GridLength ValuesNameColumnWidth { get; set; } = new(120);

    [ObservableProperty]
    public partial GridLength ValuesTypeColumnWidth { get; set; } = new(80);

    partial void OnIsDarkChanged(bool value)
    {
        if (Application.Current is { } app) app.RequestedThemeVariant = value ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    partial void OnShowOnlyChangesChanged(bool value) => RebuildFileColumns();
    partial void OnHideEmptyAddedNodesChanged(bool value) => RebuildFileColumns();

    private void RebuildFileColumns()
    {
        foreach (var column in FileColumns) column.Rebuild();
    }

    /// <summary>Open every key of the file columns.</summary>
    [RelayCommand]
    private void ExpandAll()
    {
        foreach (var column in FileColumns) column.Rows.ExpandAll(true);
    }

    /// <summary>Close every key of the file columns.</summary>
    [RelayCommand]
    private void CollapseAll()
    {
        foreach (var column in FileColumns) column.Rows.ExpandAll(false);
    }

    // ---- The selection that the columns share -------------------------------------------------------

    public string? SelectedKeyPath { get; private set; }

    /// <summary>The names of the selected values (empty for the default one), the last one picked at the end.</summary>
    public IReadOnlyList<string> SelectedValueNames { get; private set; } = [];

    /// <summary>The column where the user last selected something, by its <see cref="ColumnViewModelBase.Identity"/>.</summary>
    private object? _lastUsed;

    /// <summary>What the status bar says of the last comparison.</summary>
    private string _comparedText = NothingCompared;

    /// <summary>What it said when F3 last stopped.</summary>
    private string? _stopText;

    /// <summary>
    /// F3 and Shift+F3: go to the next stop, or to the one before, in the column that has the focus, or else in the last
    /// one used, or else in the first file compared with the reference. Gives that column.
    /// </summary>
    public ColumnViewModelBase? GoToNext(ColumnViewModelBase? focused, bool forward)
    {
        var column = focused ?? Columns.FirstOrDefault(column => column.Identity.Equals(_lastUsed)) ?? FileColumns.ElementAtOrDefault(1) ?? Columns.FirstOrDefault();
        if (column is not null) StatusText = _stopText = column.GoToNext(forward);
        return column;
    }

    /// <summary>The user selected something in a column: where F3 stopped is not told any more.</summary>
    private void OnSelected(ColumnViewModelBase source)
    {
        _lastUsed = source.Identity;
        if (StatusText == _stopText) StatusText = _comparedText;
    }

    /// <summary>
    /// The user selected a key in a column: the others follow, and no value is selected any more (they
    /// belonged to the previous key).
    /// </summary>
    public void OnColumnKeySelected(ColumnViewModelBase source, string? keyPath)
    {
        OnSelected(source);
        (SelectedKeyPath, SelectedValueNames) = (keyPath, []);
        foreach (var column in Columns.Where(column => column != source))
        {
            column.FollowKey();
            column.FollowValues();
        }
    }

    /// <summary>The user selected values in a column, or none: the others follow.</summary>
    public void OnColumnValuesSelected(ColumnViewModelBase source, IReadOnlyList<string> names)
    {
        OnSelected(source);
        SelectedValueNames = names;
        foreach (var column in Columns.Where(column => column != source)) column.FollowValues();
    }

    // ---- Loading files ------------------------------------------------------------------------------

    private const string Loading = "Loading…";

    /// <summary>At most this many load problems are listed in the status bar.</summary>
    private const int MaxProblemsShown = 10;

    /// <summary>
    /// What went wrong with the last files (unreadable, already added, no key). The status bar tells it, and
    /// tells it again beside the count of the comparison that follows.
    /// </summary>
    private readonly List<string> _loadProblems = [];

    /// <summary>Files given while others are loaded wait for them.</summary>
    private readonly SemaphoreSlim _oneLoadAtATime = new(1);
    private int _loads;

    /// <summary>Whether files are being listed or read.</summary>
    public bool IsLoading => _loads > 0;

    private async Task LoadInTurnAsync(Func<Task> load)
    {
        _loads++;
        await _oneLoadAtATime.WaitAsync();
        try
        {
            StatusText = Loading;
            await load();
        }
        finally
        {
            _oneLoadAtATime.Release();
            _loads--;
        }
    }

    /// <summary>
    /// Load the files and folders given on the command line (as a drop does), then compare them when there are
    /// at least two. The window shows meanwhile.
    /// </summary>
    public async Task OpenAtStartAsync(IEnumerable<string> paths)
    {
        await HandleDroppedPathsAsync(paths);
        if (LoadedFiles.Count(static file => file.IsChecked) >= 2) await CompareAsync();
    }

    /// <summary>Choose .reg files, and load them.</summary>
    public async Task BrowseFilesAsync(IStorageProvider storage)
    {
        var picked = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select .reg files to compare",
            AllowMultiple = true,
            FileTypeFilter =
            [
                new FilePickerFileType("Registry files") { Patterns = ["*.reg"] },
                new FilePickerFileType("All files") { Patterns = ["*.*"] },
            ],
        });
        var paths = picked.Select(static file => file.TryGetLocalPath()).OfType<string>().ToList();
        if (paths.Count > 0) await LoadInTurnAsync(() => AddFilesAsync(paths, []));
    }

    /// <summary>
    /// Load the .reg files dropped, and those of the folders dropped. They are looked for off the UI thread: the
    /// drop returns at once. Nothing found, and paths that could not be read, are told in the status bar.
    /// </summary>
    public Task HandleDroppedPathsAsync(IEnumerable<string> paths)
    {
        var given = paths.ToList();
        return LoadInTurnAsync(async () =>
        {
            var unreadable = new List<string>();
            try
            {
                var files = await Task.Run(() => DragDropService.ResolveDroppedPaths(given, unreadable));
                await AddFilesAsync(files, unreadable);
                if (files.Count == 0 && unreadable.Count == 0) StatusText = "No .reg file found in what was given";
            }
            catch (Exception ex)
            {
                Trace.TraceError(ex.ToString());
                StatusText = $"The files could not be listed: {ex.Message}";
                if (!IsComparing) _loadProblems.Clear();
            }
        });
    }

    /// <summary>
    /// Add files to the list, each one ticked. One that is there already is not added twice; one without any key
    /// is, with a word about it. When the display follows the list, the comparison is then made again, once.
    /// </summary>
    private async Task AddFilesAsync(IReadOnlyList<string> paths, IReadOnlyList<string> unreadable)
    {
        // A running comparison is still to tell the ones it has, beside its count.
        if (!IsComparing) _loadProblems.Clear();
        _loadProblems.AddRange(unreadable.Select(static path => $"Could not read: {path}"));

        var added = 0;
        foreach (var path in paths)
        {
            if (await AddFileAsync(path)) added++;
        }

        var comparing = added > 0 && _following;
        if (_loadProblems.Count > 0) StatusText = WithLoadProblems(null);
        // A comparison that follows says what it found.
        else if (!comparing && StatusText == Loading) StatusText = "";
        if (comparing) _ = CompareAsync();
        // They have just been told: not again beside the count of a later comparison.
        else if (added == 0 && !IsComparing) _loadProblems.Clear();
    }

    /// <summary>Read a file, off the UI thread, and add it to the list; false when it is not added.</summary>
    private async Task<bool> AddFileAsync(string path)
    {
        try
        {
            path = Path.GetFullPath(path);
            if (LoadedFiles.Any(file => file.File.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
            {
                _loadProblems.Add($"Ignored (already added): {path}");
                return false;
            }

            var file = await Task.Run(() => RegFileParser.Parse(path));
            if (file.Data.Count == 0) _loadProblems.Add($"No registry key in: {path}");
            LoadedFiles.Add(new LoadedFileViewModel(this, file));
            UpdateNames();
            UpdateReference();
            return true;
        }
        catch (Exception ex)
        {
            Trace.TraceError(ex.ToString());
            _loadProblems.Add($"Failed to load {path}: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// <paramref name="text"/> followed by the load problems still to tell (the first ones, when there are
    /// many), or the problems alone when <paramref name="text"/> is null.
    /// </summary>
    private string WithLoadProblems(string? text)
    {
        var parts = _loadProblems.Take(MaxProblemsShown);
        if (text is not null) parts = parts.Prepend(text);
        if (_loadProblems.Count > MaxProblemsShown) parts = parts.Append($"… and {_loadProblems.Count - MaxProblemsShown} more");
        return string.Join("   |   ", parts);
    }

    // ---- The list of files --------------------------------------------------------------------------

    /// <summary>
    /// Remove a file: by its X in the list, or that of its column. Its column goes at once; when the display
    /// follows the list, the comparison is made again without it. The search columns stay: they keep the results
    /// they were made with.
    /// </summary>
    public void RemoveLoadedFile(LoadedFileViewModel file)
    {
        // What was said about it (no key, already added) is not told any more.
        _loadProblems.RemoveAll(problem => problem.EndsWith(": " + file.File.Path, StringComparison.OrdinalIgnoreCase));
        LoadedFiles.Remove(file);
        UpdateReference();
        UpdateNames();
        if (LoadedFiles.Count == 0) _following = false;

        if (FileColumns.FirstOrDefault(column => column.File == file.File) is { } column) Columns.Remove(column);
        CompareAgain();
    }

    /// <summary>The X of a column: a file column goes with its file.</summary>
    public void RemoveColumn(ColumnViewModelBase column)
    {
        if (column is FileColumnViewModel { File: var file } && LoadedFiles.FirstOrDefault(loaded => loaded.File == file) is { } loaded) RemoveLoadedFile(loaded);
        else
        {
            Columns.Remove(column);
            // Not to keep the files it searched in memory.
            if (_lastUsed == column) _lastUsed = null;
        }
    }

    /// <summary>Name the files again: the others of the list decide how much of a path tells one apart.</summary>
    private void UpdateNames()
    {
        var paths = LoadedFiles.Select(static file => file.File.Path).ToList();
        var folders = paths.Select(Path.GetDirectoryName).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        foreach (var (file, shortName) in LoadedFiles.Zip(FileNames.Distinct(paths)))
        {
            file.DisplayName = folders > 1 ? file.File.Path : file.File.FileName;
            file.ShortName = shortName;
        }
    }

    /// <summary>Set while the application itself writes <see cref="ReferenceFile"/>: it is not the user's choice.</summary>
    private bool _settingReference;

    private void SetReference(LoadedFileViewModel? file)
    {
        _settingReference = true;
        try { ReferenceFile = file; }
        finally { _settingReference = false; }
    }

    /// <summary>The first file is the reference by default, and when the reference is removed.</summary>
    private void UpdateReference()
    {
        if (ReferenceFile is null || !LoadedFiles.Contains(ReferenceFile)) SetReference(LoadedFiles.FirstOrDefault());
    }

    /// <summary>
    /// The user chose a reference: it takes part in the comparison, so it is ticked if it was not (which
    /// compares again).
    /// </summary>
    partial void OnReferenceFileChanged(LoadedFileViewModel? value)
    {
        if (_settingReference || value is null) return;
        if (value.IsChecked) CompareAgain();
        else value.IsChecked = true;
    }

    /// <summary>A file was ticked or unticked.</summary>
    internal void OnFileTicked() => CompareAgain();

    // ---- The comparison -----------------------------------------------------------------------------

    /// <summary>How long the full progress bar shows at the end of a comparison (none in the tests).</summary>
    internal static TimeSpan DoneShown { get; set; } = TimeSpan.FromMilliseconds(150);

    /// <summary>The display follows the file list: from the first comparison until the list is emptied.</summary>
    private bool _following;

    /// <summary>The list changed while it was compared.</summary>
    private bool _comparePending;

    /// <summary>The file list changed: compare again, if the display follows it.</summary>
    private void CompareAgain()
    {
        if (_following || IsComparing) _ = CompareAsync();
    }

    /// <summary>Compare the ticked files with the reference.</summary>
    [RelayCommand]
    private async Task CompareAsync()
    {
        // Asked while one runs: made again at its end, for the display to be that of the list as it is then.
        if (IsComparing)
        {
            _comparePending = true;
            return;
        }

        var ticked = LoadedFiles.Where(static file => file.IsChecked).ToList();
        if (ticked.Count < 2)
        {
            if (LoadedFiles.Count > 0 && !FileColumns.Any()) StatusText = WithLoadProblems("Tick at least two files to compare them");
            else ClearComparison();
            return;
        }

        _following = true;
        IsComparing = true;
        try
        {
            if (!ticked.Contains(ReferenceFile!)) SetReference(ticked[0]);
            var reference = ReferenceFile!.File;
            var changed = await ShowComparisonAsync([reference, .. ticked.Select(static file => file.File).Where(file => file != reference)]);

            // Told again by the comparison to come, if any: that of the files still loading, or this one again.
            _comparedText = $"Compared files = {ticked.Count}   |   " + changed switch
            {
                0 => "No difference",
                1 => "1 key differs (F3 goes there)",
                _ => $"{changed} keys differ (F3: next, Shift+F3: previous)",
            };
            StatusText = WithLoadProblems(_comparedText);
            if (!_comparePending && !IsLoading) _loadProblems.Clear();
            await Task.Delay(DoneShown);
        }
        catch (Exception ex)
        {
            Trace.TraceError(ex.ToString());
            ClearComparison();
            StatusText = $"The comparison failed: {ex.Message}";
        }
        finally
        {
            IsComparing = false;
            ComparisonProgress = 0;
            if (_comparePending)
            {
                _comparePending = false;
                _ = CompareAsync();
            }
        }
    }

    /// <summary>
    /// Compare files, the reference first, and replace the file columns. The comparison is made off the UI
    /// thread; the columns are then built on it, with a pause after each for the progress bar to be drawn. Gives the
    /// number of keys that differ.
    /// </summary>
    private async Task<int> ShowComparisonAsync(List<RegFile> files)
    {
        await ShowProgressAsync(0.05);
        var diff = await Task.Run(() => new DiffEngine(files));
        await ShowProgressAsync(0.25);

        var showYear = files.Select(static file => file.Modified.Year).Distinct().Count() > 1;
        var titles = FileNames.Distinct(files.Select(static file => file.Path).ToList());
        RemoveFileColumns();
        for (var i = 0; i < files.Count; i++)
        {
            // A file removed meanwhile gets no column: the comparison is about to be made again.
            if (!LoadedFiles.Any(loaded => loaded.File == files[i])) continue;
            // Before the search columns, which stay as they are.
            Columns.Insert(FileColumns.Count(), new FileColumnViewModel(this, diff, i, titles[i], showYear));
            await ShowProgressAsync(0.25 + 0.7 * (i + 1) / files.Count);
        }

        // The key and the values selected before, or meanwhile in a column already there.
        foreach (var column in FileColumns)
        {
            column.FollowKey();
            column.FollowValues();
        }
        ComparisonProgress = 1;
        return diff.ChangedKeys;
    }

    /// <summary>
    /// Show the progress, and let the window draw it. <c>Task.Yield()</c> would come back before the next frame
    /// (<see cref="DispatcherPriority.Default"/> goes before <see cref="DispatcherPriority.Render"/>); an empty
    /// job of a lower priority comes after it.
    /// </summary>
    private async Task ShowProgressAsync(double progress)
    {
        ComparisonProgress = progress;
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
    }

    private void RemoveFileColumns()
    {
        foreach (var column in FileColumns.ToList()) Columns.Remove(column);
    }

    /// <summary>
    /// Nothing is compared any more: the file columns go, the search columns stay. So do the selected key and
    /// values: a second file ticked again selects them again.
    /// </summary>
    private void ClearComparison()
    {
        RemoveFileColumns();
        _comparedText = NothingCompared;
        StatusText = WithLoadProblems(_comparedText);
        _loadProblems.Clear();
    }

    // ---- The searches -------------------------------------------------------------------------------

    /// <summary>
    /// Search the ticked files (all of them when none is) for the text typed, off the UI thread, and add a
    /// column with what was found.
    /// </summary>
    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task AddSearchColumnAsync()
    {
        var term = SearchTerm.Trim();
        if (term.Length == 0) return;

        var files = LoadedFiles.Where(static file => file.IsChecked).ToList();
        if (files.Count == 0) files = [.. LoadedFiles];
        var results = await Task.WhenAll(files.Select(loaded =>
        {
            var (file, name) = (loaded.File, loaded.ShortName);
            return Task.Run(() => new SearchColumnViewModel.FileResults(file, name, RegSearch.Find(file, term)));
        }));

        var column = new SearchColumnViewModel(this, term, results);
        Columns.Add(column);
        // To its first result, which the other columns show too.
        GoToNext(column, forward: true);
    }
}
