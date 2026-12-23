using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RegCompare.Interop;
using RegCompare.Services;
using RegCompare.ViewModels;

namespace RegCompare.Views;

/// <summary>The main window, and what only it can do: choose files, take a drop, read keys, scroll to a new column.</summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        SmoothWheel.Attach(this);
        DragDrop.SetAllowDrop(this, true);
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private MainWindowViewModel? Main => DataContext as MainWindowViewModel;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (Main is not { } main) return;
        main.Columns.CollectionChanged += OnColumnsChanged;
        if (!TitleBar.IsLeftToUs) return;
        // As early as possible, for the title bar not to flash white, and again once the window is open.
        PaintTitleBar();
        Opened += (_, _) => PaintTitleBar();
        main.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(MainWindowViewModel.IsDark)) PaintTitleBar();
        };
    }

    // Once Avalonia has drawn the window in its new theme.
    private void PaintTitleBar() => Dispatcher.UIThread.Post(() =>
    {
        if (TryGetPlatformHandle() is { } window) TitleBar.Paint(window.Handle, Main is { IsDark: true });
    }, DispatcherPriority.Background);

    // A search column is added after the others: scroll there, once it has its room. Enter would seem to do
    // nothing when the file columns fill the window. (Not to infinity: the scroll viewer would remember it, and
    // move when the columns overflow later.) The keyboard goes on from the first result, unless there is none:
    // the text can then be corrected.
    private void OnColumnsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is not [SearchColumnViewModel search]) return;
        Dispatcher.UIThread.Post(() =>
        {
            ColumnsScroller.Offset = new Vector(ColumnsScroller.ScrollBarMaximum.X, 0);
            if (SearchBox.IsFocused && search.SelectedNode is not null) ViewOf(search)?.FocusTree();
        }, DispatcherPriority.Background);
    }

    private ColumnView? ViewOf(ColumnViewModelBase column) =>
        this.GetVisualDescendants().OfType<ColumnView>().FirstOrDefault(view => view.DataContext == column);

    private async void OnBrowseClick(object? sender, RoutedEventArgs e)
    {
        if (Main is not { } main) return;
        try
        {
            await main.BrowseFilesAsync(StorageProvider);
        }
        catch (Exception ex)
        {
            main.StatusText = $"The files could not be opened: {ex.Message}";
        }
    }

    private void OnSearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        Main?.AddSearchColumnCommand.Execute(null);
        e.Handled = true;
    }

    // ---- Files dropped ------------------------------------------------------------------------------

    private void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var paths = e.DataTransfer.TryGetFiles()?.Select(static file => file.TryGetLocalPath()).OfType<string>().ToList();
        // Read off the UI thread: the drop, and the program it comes from, are not held.
        if (paths is { Count: > 0 }) _ = Main?.HandleDroppedPathsAsync(paths);
    }

    // ---- The keys of the window -----------------------------------------------------------------------

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled) return;
        switch (e.Key, e.KeyModifiers)
        {
            case (Key.F1, _): OnF1(); break;
            case (Key.F3, KeyModifiers.None or KeyModifiers.Shift): GoToNext(forward: e.KeyModifiers == KeyModifiers.None); break;
            case (Key.F, KeyModifiers.Control):
                SearchBox.Focus();
                SearchBox.SelectAll();
                break;
            default: return;
        }
        e.Handled = true;
    }

    /// <summary>Go to the next difference or result, or to the one before, in the column that has the focus.</summary>
    private void GoToNext(bool forward)
    {
        var focused = (FocusManager?.GetFocusedElement() as Visual)?.FindAncestorOfType<ColumnView>()?.DataContext as ColumnViewModelBase;
        if (Main?.GoToNext(focused, forward) is { } column) ViewOf(column)?.FocusSelection();
    }

    // ---- The documentation --------------------------------------------------------------------------

    private void OnHelpClick(object? sender, RoutedEventArgs e) => OpenHelp();

    /// <summary>When F1 was last down. Held, the key repeats: that opens one page, not many.</summary>
    private long _lastF1;

    private void OnF1()
    {
        var (now, last) = (Environment.TickCount64, _lastF1);
        _lastF1 = now;
        if (now - last > 1000) OpenHelp();
    }

    /// <summary>Open the documentation in the browser, whose start is not waited for here; the status bar says when that fails.</summary>
    private async void OpenHelp()
    {
        try
        {
            await Task.Run(HelpLauncher.Open);
        }
        catch (Exception ex)
        {
            if (Main is { } main) main.StatusText = $"The documentation could not be opened: {ex.Message}";
        }
    }
}
