using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using RegCompare.Interop;
using RegCompare.ViewModels;
using RegCompare.Views;
using Xunit;

namespace RegCompare.Tests;

/// <summary>The wheel, over all that scrolls in the window.</summary>
[Collection("Headless")]
public sealed class SmoothWheelTests(HeadlessSession headless) : WindowTestBase(headless)
{
    /// <summary>How far a notch goes in a list that shows more than that, as this Windows is set.</summary>
    private static readonly double Notch = MouseWheel.LinesPerNotch * 30.0;

    private static readonly Pointer Mouse = new(0, PointerType.Mouse, isPrimary: true);

    /// <summary>
    /// Four files of 200 keys. The first key has 24 values, of one to six lines. All differ from the reference, for every
    /// value to show.
    /// </summary>
    private async Task<(MainWindowViewModel Vm, MainWindow Window)> OpenLongFilesAsync(int width = 1600)
    {
        string File(string name, string data)
        {
            var values = Enumerable.Range(0, 24).Select(i => $"\"v{i:00}\"=\"{string.Join('\n', Enumerable.Repeat(data, i * 7 % 6 + 1))}\"\n");
            var keys = Enumerable.Range(1, 199).Select(i => $"[{Contoso}\\k{i:000}]\n\"v\"=\"{data}\"\n");
            return Write(name, $"[{Contoso}\\k000]\n{string.Concat(values)}{string.Concat(keys)}");
        }
        var (vm, window) = Open(File("a.reg", "a"), File("b.reg", "b"), File("c.reg", "c"), File("d.reg", "d"));
        window.Width = width;
        await Compare(vm, window);
        await DrawAsync(window);
        return (vm, window);
    }

    /// <summary>
    /// Turn the wheel over the middle of a control. As Windows counts them, the notches up are positive. Only the first
    /// step of the move is made then.
    /// </summary>
    private static void Wheel(Control over, double notches, KeyModifiers keys = KeyModifiers.None, bool tilt = false)
    {
        var window = TopLevel.GetTopLevel(over)!;
        var at = over.TranslatePoint(new Point(over.Bounds.Width / 2, over.Bounds.Height / 2), window)!.Value;
        var under = window.InputHitTest(at) as Interactive;
        Assert.True(under is not null && (under == over || over.IsVisualAncestorOf(under)), $"{under} is there");
        under.RaiseEvent(new PointerWheelEventArgs(under, Mouse, window, at, 0, default, keys, tilt ? new Vector(notches, 0) : new Vector(0, notches)));
    }

    /// <summary>Draw what has just opened, for the pointer to find what is under it.</summary>
    private static async Task DrawAsync(Window window)
    {
        for (var i = 0; i < 5; i++)
        {
            await Task.Delay(1);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Pump(window);
        }
    }

    /// <summary>Let the screen draw until an area moves no more, that is not for three frames.</summary>
    private static async Task SettleAsync(Window window, ScrollViewer area, Action? meanwhile = null)
    {
        var (place, clock, still) = (area.Offset, Stopwatch.StartNew(), Stopwatch.StartNew());
        while (still.ElapsedMilliseconds < 50)
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), "it does not stop");
            // Not a sleep: the timers of the application need the thread.
            await Task.Delay(1);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Pump(window);
            meanwhile?.Invoke();
            if (area.Offset != place) still.Restart();
            place = area.Offset;
        }
    }

    /// <summary>The places that an area goes through from now on, the present one first.</summary>
    private static List<Vector> Watch(ScrollViewer area)
    {
        List<Vector> places = [area.Offset];
        area.PropertyChanged += (_, change) =>
        {
            if (change.Property == ScrollViewer.OffsetProperty) places.Add(area.Offset);
        };
        return places;
    }

    private static ScrollViewer AreaOf(ListBox list) => (ScrollViewer)list.Scroll!;

    /// <summary>The rows that a list shows, and where.</summary>
    private static Dictionary<object, double> RowsOn(ListBox list) => list.GetRealizedContainers()
        .Where(row => row.TranslatePoint(default, list) is { } at && at.Y > -row.Bounds.Height && at.Y < list.Bounds.Height)
        .ToDictionary(row => row.DataContext!, row => row.TranslatePoint(default, list)!.Value.Y);

    // The list answers at once, then goes on by steps, without ever going back, to the distance set in Windows. The notches
    // add up; one the other way turns back from where the list is; a click or a key stops it there.
    [Fact]
    public Task ANotch_ScrollsBySteps() => Run(async () =>
    {
        var (vm, window) = await OpenLongFilesAsync();
        var tree = TreeOf(window, FileColumns(vm)[1]);
        var area = AreaOf(tree);

        var places = Watch(area);
        Wheel(tree, -1);
        Assert.InRange(area.Offset.Y, 1, Notch - 1);
        await SettleAsync(window, area);
        Assert.Equal(Notch, area.Offset.Y, 1.0);
        Assert.True(places.Count > 4, $"{places.Count} places");
        Assert.Equal(places.OrderBy(static place => place.Y), places);

        Wheel(tree, -1);
        Wheel(tree, -2);
        await SettleAsync(window, area);
        Assert.Equal(4 * Notch, area.Offset.Y, 2.0);

        Wheel(tree, -3);
        var turn = area.Offset.Y;
        Wheel(tree, 1);
        await SettleAsync(window, area);
        Assert.Equal(turn - Notch, area.Offset.Y, 1.0);

        // Up to the first row, and no further.
        Wheel(tree, 50);
        await SettleAsync(window, area);
        Assert.Equal(default, area.Offset);

        foreach (var stop in new RoutedEventArgs[]
                 {
                     new PointerPressedEventArgs(window, Mouse, window, default, 0, default, KeyModifiers.None),
                     new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.F9 },
                 })
        {
            Wheel(tree, -5);
            var place = area.Offset;
            window.RaiseEvent(stop);
            await SettleAsync(window, area);
            Assert.Equal(place, area.Offset);
        }

        // A touchpad counts in small parts of a notch: they are not animated.
        var before = area.Offset.Y;
        Wheel(tree, -0.25);
        Assert.Equal(before + Notch / 4, area.Offset.Y, 1.0);
        window.Close();
    });

    // A list creates only the rows it shows, and estimates the height of the others: the height of the whole changes while
    // it scrolls. Each notch goes all the way all the same, up as well as down.
    [Fact]
    public Task RowsOfAnyHeight_ScrollAllTheWay() => Run(async () =>
    {
        var (vm, window) = await OpenLongFilesAsync();
        var column = FileColumns(vm)[1];
        column.SelectedNode = column.NodeAt($@"{Contoso}\k000");
        Pump(window);
        var grid = GridOf(window, column);
        var area = AreaOf(grid);
        grid.ScrollIntoView(23);
        Pump(window);

        var ends = new HashSet<double>();
        foreach (var way in new[] { 1, -1 })
        {
            while (true)
            {
                var before = RowsOn(grid);
                Wheel(grid, way);
                await SettleAsync(window, area);
                ends.Add(area.ScrollBarMaximum.Y);
                if (area.Offset.Y == (way > 0 ? 0 : area.ScrollBarMaximum.Y)) break;
                var after = RowsOn(grid);
                var kept = before.Keys.Where(after.ContainsKey).ToList();
                Assert.NotEmpty(kept);
                Assert.All(kept, row => Assert.Equal(way * Notch, after[row] - before[row], 1.0));
            }
            Assert.Contains(grid.Items[way > 0 ? 0 : 23]!, RowsOn(grid).Keys);
        }
        Assert.True(ends.Count > 1, "the height of the whole did not change");
        window.Close();
    });

    // Shift lays the wheel on its side, and a wheel may tilt: the columns area goes sideways, as smoothly, whatever it is
    // over, and even while Shift repeats. Upright, the wheel does nothing there.
    [Fact]
    public Task TheColumns_ScrollSideways() => Run(async () =>
    {
        var (vm, window) = await OpenLongFilesAsync(width: 900);
        var columns = window.FindControl<ScrollViewer>("ColumnsScroller")!;
        Assert.True(columns.ScrollBarMaximum.X > 3 * Notch);
        var tree = TreeOf(window, FileColumns(vm)[1]);

        var places = Watch(columns);
        Wheel(tree, -1, KeyModifiers.Shift);
        Assert.InRange(columns.Offset.X, 1, Notch - 1);
        await SettleAsync(window, columns, () => tree.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.LeftShift, KeyModifiers = KeyModifiers.Shift }));
        Assert.Equal(Notch, columns.Offset.X, 1.0);
        Assert.True(places.Count > 4, $"{places.Count} places");
        Assert.Equal(default, AreaOf(tree).Offset);

        Wheel(tree, -1, tilt: true);
        await SettleAsync(window, columns);
        Assert.Equal(2 * Notch, columns.Offset.X, 1.0);
        Wheel(tree, 9, tilt: true);
        await SettleAsync(window, columns);
        Assert.Equal(default, columns.Offset);

        Wheel(ViewOf(window, FileColumns(vm)[1]).GetVisualDescendants().OfType<TextBlock>().First().FindAncestorOfType<Border>()!, -1);
        await SettleAsync(window, columns);
        Assert.Equal(default, columns.Offset);

        // A list wider than its column goes sideways first.
        var grid = GridOf(window, FileColumns(vm)[1]);
        vm.ValuesNameColumnWidth = new GridLength(600);
        FileColumns(vm)[1].SelectedNode = FileColumns(vm)[1].NodeAt($@"{Contoso}\k000");
        Pump(window);
        Assert.True(AreaOf(grid).ScrollBarMaximum.X > Notch);
        Wheel(grid, -1, KeyModifiers.Shift);
        await SettleAsync(window, AreaOf(grid));
        Assert.Equal((Notch, 0), (AreaOf(grid).Offset.X, columns.Offset.X));
        window.Close();
    });

    // Closed, a drop-down list that has the focus keeps its value whatever the wheel does; open, it scrolls like the rest.
    [Fact]
    public Task ADropDownList_ScrollsOpen_AndIgnoresTheWheelClosed() => Run(async () =>
    {
        var files = Enumerable.Range(0, 40).Select(i => Write($"f{i:00}.reg", $"[{Contoso}]\n\"v\"=\"{i}\"\n")).ToArray();
        var (vm, window) = Open(files[0]);
        await vm.HandleDroppedPathsAsync(files[1..]);
        await Idle(vm, window);
        var list = window.GetVisualDescendants().OfType<ComboBox>().Single();
        vm.ReferenceFile = vm.LoadedFiles[20];
        await Idle(vm, window);
        list.Focus();
        Assert.True(list.IsFocused);
        await DrawAsync(window);
        foreach (var tilt in new[] { false, true })
        {
            foreach (var notches in new[] { -1, 1, 1 }) Wheel(list, notches, tilt: tilt);
            Wheel(list, 1, KeyModifiers.Shift, tilt);
            Pump(window);
            Assert.Same(vm.LoadedFiles[20], vm.ReferenceFile);
        }

        list.IsDropDownOpen = true;
        Pump(window);
        var area = list.GetRealizedContainers().First().FindAncestorOfType<ScrollViewer>()!;
        Assert.NotSame(window, TopLevel.GetTopLevel(area));
        area.Offset = default;
        await DrawAsync(window);
        Wheel(area, -1);
        Assert.InRange(area.Offset.Y, 1, Notch - 1);
        await SettleAsync(window, area);
        Assert.Equal(Notch, area.Offset.Y, 1.0);
        Assert.Same(vm.LoadedFiles[20], vm.ReferenceFile);
        list.IsDropDownOpen = false;
        window.Close();
    });

    // The files at the top show three at a time: a notch goes a page at most, none is skipped. The search box holds one
    // line, which stays where it is.
    [Fact]
    public Task SmallAreas_AreNotOvershot() => Run(async () =>
    {
        var files = Enumerable.Range(0, 12).Select(i => Write($"f{i:00}.reg", $"[{Contoso}]\n\"v\"=\"{i}\"\n")).ToArray();
        var (vm, window) = Open(files[0]);
        await vm.HandleDroppedPathsAsync(files[1..]);
        await Idle(vm, window);
        await DrawAsync(window);
        var area = window.GetVisualDescendants().OfType<ScrollViewer>().First(static area => area.GetVisualDescendants().OfType<CheckBox>().Any());
        Wheel(area, -1);
        await SettleAsync(window, area);
        Assert.Equal(Math.Min(Notch, area.Viewport.Height), area.Offset.Y, 1.0);

        var box = window.FindControl<TextBox>("SearchBox")!;
        box.Text = "text";
        Pump(window);
        var line = box.GetVisualDescendants().OfType<ScrollViewer>().Single();
        Wheel(box, -1);
        await SettleAsync(window, line);
        Assert.Equal(default, line.Offset);
        window.Close();
    });
}
