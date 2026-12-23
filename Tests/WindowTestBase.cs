using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RegCompare.ViewModels;
using RegCompare.Views;
using Xunit;

namespace RegCompare.Tests;

/// <summary>
/// The application without a screen: the real views, driven as a user would, with real text (Skia
/// and the Inter font, as the application draws it).
/// </summary>
public static class HeadlessApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UseSkia()
        .WithInter()
        // Menus and drop-down lists have a window of their own, as on Windows.
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, OverlayPopups = false });
}

/// <summary>One Avalonia application per process: every window test shares it.</summary>
public sealed class HeadlessSession : IDisposable
{
    public HeadlessUnitTestSession Session { get; } = HeadlessUnitTestSession.StartNew(typeof(HeadlessApp));

    public void Dispose() => Session.Dispose();
}

[CollectionDefinition("Headless")]
public sealed class HeadlessCollection : ICollectionFixture<HeadlessSession>;

/// <summary>What the tests of the window share: the window, a folder for their files, and what a user does.</summary>
public abstract class WindowTestBase : IDisposable
{
    protected const string Contoso = @"HKEY_LOCAL_MACHINE\SOFTWARE\Contoso";
    protected const string Browser = @"HKEY_LOCAL_MACHINE\SOFTWARE\Contoso\Browser";

    private readonly HeadlessSession _headless;
    private readonly string _dir = Directory.CreateTempSubdirectory().FullName;

    protected WindowTestBase(HeadlessSession headless)
    {
        _headless = headless;
        MainWindowViewModel.DoneShown = TimeSpan.Zero;
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    protected string PathOf(string name) => Path.Combine(_dir, name);

    protected string Write(string name, string body)
    {
        File.WriteAllText(PathOf(name), "Windows Registry Editor Version 5.00\r\n\r\n" + body.ReplaceLineEndings("\r\n") + "\r\n");
        return PathOf(name);
    }

    protected Task Run(Func<Task> test) => _headless.Session.Dispatch(async () =>
    {
        await test();
        return true;
    }, CancellationToken.None);

    protected static (MainWindowViewModel Vm, MainWindow Window) Open(params string[] files)
    {
        var vm = new MainWindowViewModel();
        var window = new MainWindow { DataContext = vm, Width = 1600, Height = 900 };
        window.Show();
        foreach (var file in files)
        {
            var added = vm.HandleDroppedPathsAsync([file]);
            for (var i = 0; i < 1000 && !added.IsCompleted; i++) { Thread.Sleep(5); Pump(window); }
            Assert.True(added.IsCompletedSuccessfully);
        }
        Assert.Equal(files.Length, vm.LoadedFiles.Count);
        Pump(window);
        return (vm, window);
    }

    protected static void Pump(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Wait until no comparison runs (a replayed one included), then let the views catch up.</summary>
    protected static async Task Idle(MainWindowViewModel vm, Window window)
    {
        for (var round = 0; round < 2; round++)
        {
            for (var i = 0; i < 2000 && (vm.IsComparing || vm.IsLoading); i++) await Task.Delay(5);
            Pump(window);
        }
        Assert.False(vm.IsComparing);
    }

    protected static async Task Compare(MainWindowViewModel vm, Window window)
    {
        await vm.CompareCommand.ExecuteAsync(null);
        await Idle(vm, window);
    }

    /// <summary>Search, as Enter in the search box does.</summary>
    protected static async Task<SearchColumnViewModel> Search(MainWindowViewModel vm, Window window, string term)
    {
        vm.SearchTerm = term;
        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        Pump(window);
        return (SearchColumnViewModel)vm.Columns[^1];
    }

    // ---- The columns --------------------------------------------------------------------------------

    protected static List<FileColumnViewModel> FileColumns(MainWindowViewModel vm) => vm.Columns.OfType<FileColumnViewModel>().ToList();

    protected static ColumnView ViewOf(Window window, ColumnViewModelBase column) =>
        window.GetVisualDescendants().OfType<ColumnView>().Single(v => ReferenceEquals(v.DataContext, column));

    /// <summary>The list that shows the keys of a file, or those found by a search.</summary>
    protected static ListBox TreeOf(Window window, ColumnViewModelBase column) =>
        ViewOf(window, column).GetVisualDescendants().OfType<ListBox>().Single(static list => list.Name == "Tree");

    protected static ListBox GridOf(Window window, ColumnViewModelBase column) => ViewOf(window, column).FindControl<ListBox>("ValuesGrid")!;

    /// <summary>The names of the values selected in a column.</summary>
    protected static IEnumerable<string> ValuesOf(ColumnViewModelBase column) => column.SelectedValueRows.Select(static row => row.Name);

    // ---- The mouse and the keyboard -----------------------------------------------------------------

    /// <summary>Click on a row of a list, on its text.</summary>
    protected static void Click(Window window, ListBox list, object row, RawInputModifiers keys = RawInputModifiers.None, MouseButton button = MouseButton.Left)
    {
        list.ScrollIntoView(row);
        Pump(window);
        // Not on the arrow of a key, which only opens it; a deep key may start past the edge of its list.
        var text = list.ContainerFromItem(row)!.GetVisualDescendants().OfType<TextBlock>().First();
        var at = text.TranslatePoint(new Point(4, text.Bounds.Height / 2), window)!.Value;
        at = at.WithX(Math.Min(at.X, list.TranslatePoint(new Point(list.Bounds.Width - 30, 0), window)!.Value.X));
        window.MouseMove(at, keys);
        window.MouseDown(at, button, keys);
        window.MouseUp(at, button, keys);
        Pump(window);
    }

    protected static void Press(Window window, PhysicalKey key, RawInputModifiers with = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, with);
        window.KeyReleaseQwerty(key, with);
        Pump(window);
    }
}
