using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using RegCompare.Services;
using RegCompare.ViewModels;
using RegCompare.Views;
using Xunit;

namespace RegCompare.Tests;

/// <summary>
/// The main window with three exports: when the comparison is made again, and what stays selected.
/// </summary>
[Collection("Headless")]
public sealed class MainWindowTests : WindowTestBase
{
    private const string Extra = @"HKEY_LOCAL_MACHINE\SOFTWARE\Contoso\Extra";

    private readonly string _baseline;
    private readonly string _ws1;
    private readonly string _ws2;

    public MainWindowTests(HeadlessSession headless) : base(headless)
    {
        _baseline = Write("baseline.reg", $"""
            [{Contoso}]
            "Version"="1.0"

            [{Browser}]
            @="b"
            "HomepageLocation"="https://intranet"
            "Same"="s"
            """);
        // A different home page and default value, and an added key without values.
        _ws1 = Write("ws1.reg", $"""
            [{Contoso}]
            "Version"="1.0"

            [{Browser}]
            @="w"
            "HomepageLocation"="https://example.com"
            "Same"="s"

            [{Extra}]
            """);
        // Only the version differs.
        _ws2 = Write("ws2.reg", $"""
            [{Contoso}]
            "Version"="2.0"

            [{Browser}]
            @="b"
            "HomepageLocation"="https://intranet"
            "Same"="s"
            """);
    }

    private static KeyNodeViewModel? Find(IEnumerable<KeyNodeViewModel> nodes, string path)
    {
        foreach (var node in nodes)
        {
            if (string.Equals(node.Path, path, StringComparison.OrdinalIgnoreCase)) return node;
            if (Find(node.Children, path) is { } below) return below;
        }
        return null;
    }

    /// <summary>Select a key, then a value, in a file column, as clicks do.</summary>
    private static void Select(Window window, FileColumnViewModel column, string key, string? value)
    {
        // A click reaches a row its parents show: they are opened first, as the user would.
        var node = Find(column.Rows.Roots, key)!;
        for (var parent = node.Parent; parent is not null; parent = parent.Parent) parent.IsExpanded = true;
        Pump(window);
        TreeOf(window, column).SelectedItem = node;
        Pump(window);
        if (value is null) return;
        GridOf(window, column).SelectedItem = column.ValueRows.Single(r => r.Name == value);
        Pump(window);
    }

    // Removing a file while a comparison runs: the comparison is replayed without it.
    [Fact]
    public Task RemovingAFileDuringAComparison_ReplaysIt() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        var running = vm.CompareCommand.ExecuteAsync(null);
        Assert.True(vm.IsComparing);
        vm.RemoveLoadedFile(vm.LoadedFiles[1]);
        await running;
        await Idle(vm, window);

        Assert.Empty(FileColumns(vm));
        Assert.Equal("Compared files = 0", vm.StatusText);
        window.Close();
    });

    // A reference chosen while a comparison runs is applied by the replay.
    [Fact]
    public Task ChoosingAReferenceDuringAComparison_IsApplied() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1, _ws2);
        var running = vm.CompareCommand.ExecuteAsync(null);
        vm.ReferenceFile = vm.LoadedFiles[2];
        await running;
        await Idle(vm, window);

        Assert.Same(vm.LoadedFiles[2], vm.ReferenceFile);
        Assert.Equal("(REF) ws2.reg", FileColumns(vm)[0].Title);
        window.Close();
    });

    // Before any comparison, removing a file compares nothing.
    [Fact]
    public Task RemovingAFileBeforeAnyComparison_ComparesNothing() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1, _ws2);
        vm.RemoveLoadedFile(vm.LoadedFiles[2]);
        await Idle(vm, window);

        Assert.Empty(FileColumns(vm));
        window.Close();
    });

    // Once compared, the display follows the boxes: unticked down to one file it goes, ticked again it
    // comes back, and dropped files join it.
    [Fact]
    public Task TheDisplayFollowsTheFileList() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        Assert.Equal(2, FileColumns(vm).Count);

        vm.LoadedFiles[1].IsChecked = false;
        await Idle(vm, window);
        Assert.Empty(FileColumns(vm));

        vm.LoadedFiles[1].IsChecked = true;
        await Idle(vm, window);
        Assert.Equal(2, FileColumns(vm).Count);

        await vm.HandleDroppedPathsAsync([_ws2]);
        await Idle(vm, window);
        Assert.Equal(3, FileColumns(vm).Count);
        Assert.Equal("Compared files = 3   |   3 keys differ (F3: next, Shift+F3: previous)", vm.StatusText);
        window.Close();
    });

    // Toggling a filter or the theme keeps the selected key and value in every column.
    [Fact]
    public Task FiltersAndTheme_KeepTheSelection() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1, _ws2);
        await Compare(vm, window);
        Select(window, FileColumns(vm)[0], Browser, "HomepageLocation");
        Assert.Equal(Browser, vm.SelectedKeyPath);
        Assert.Equal(["HomepageLocation"], vm.SelectedValueNames);

        vm.ShowOnlyChanges = false;
        Pump(window);
        vm.HideEmptyAddedNodes = true;
        Pump(window);
        vm.IsDark = false;
        Pump(window);

        Assert.Equal(Browser, vm.SelectedKeyPath);
        Assert.Equal(["HomepageLocation"], vm.SelectedValueNames);
        foreach (var column in FileColumns(vm))
        {
            Assert.Equal(Browser, column.SelectedNode?.Path);
            Assert.Equal(["HomepageLocation"], ValuesOf(column));
            Assert.Equal(column.SelectedValueRows, GridOf(window, column).Selection.SelectedItems);
        }
        vm.IsDark = true;
        window.Close();
    });

    // Half a surrogate pair, in a name, a datum or a key, is no character: it is drawn, measured, copied and
    // found all the same.
    [Fact]
    public Task HalfSurrogatePairs_AreShown() => Run(async () =>
    {
        var odd = PathOf("odd.reg");
        var text = $"Windows Registry Editor Version 5.00\r\n\r\n[{Contoso}\uD800]\r\n\"n\uDC00\"=\"x\uD800y\"\r\n";
        File.WriteAllBytes(odd, [0xFF, 0xFE, .. System.Runtime.InteropServices.MemoryMarshal.AsBytes(text.AsSpan())]);
        var (vm, window) = Open(_baseline, odd);
        await Compare(vm, window);
        Select(window, FileColumns(vm)[1], Contoso + "\uD800", "n\uDC00");
        window.CaptureRenderedFrame()!.Dispose();
        Assert.Equal("x\uD800y", FileColumns(vm)[1].ValueRows.Single().DisplayValue);
        Assert.Contains("x\uD800y", ValueRowsText.Rows(FileColumns(vm)[1].ValueRows));

        vm.SearchTerm = "x\uD800";
        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        Pump(window);
        Assert.Equal("1 key in 1 file", vm.Columns.OfType<SearchColumnViewModel>().Single().InfoText);
        window.Close();
    });

    /// <summary>How the text of a row looks: its color, bold or not, struck through or not.</summary>
    private static (string Color, bool Bold, bool Struck) LookOf(ListBox list, object row, string text)
    {
        var block = list.ContainerFromItem(row)!.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == text);
        return (((Avalonia.Media.ISolidColorBrush)block.Foreground!).Color.ToUInt32().ToString("x8"), block.FontWeight == Avalonia.Media.FontWeight.Bold, block.TextDecorations is { Count: > 0 });
    }

    // Colors, bold and strike-through say how a key or a value stands against the reference, in the colors
    // of the theme; a row reused for another key takes that key's look.
    [Fact]
    public Task RowsLookLikeTheirStatus_InBothThemes() => Run(async () =>
    {
        var other = Write("other.reg", $"""
            [{Contoso}]
            "Version"="3.0"

            [{Extra}]
            "New"="1"
            """);
        var (vm, window) = Open(_baseline, other);
        vm.ShowOnlyChanges = false;
        await Compare(vm, window);
        vm.ExpandAllCommand.Execute(null);
        Pump(window);
        var column = FileColumns(vm)[1];
        var tree = TreeOf(window, column);

        foreach (var (dark, normal, added, missing, different) in new[]
        {
            (true, "ffffffff", "ffa4c46c", "ffe07070", "ff7cb0ff"),
            (false, "ff000000", "ff6b8e23", "ffcd5c5c", "ff4a78d6"),
        })
        {
            vm.IsDark = dark;
            Pump(window);
            Assert.Equal((normal, false, false), LookOf(tree, column.Rows[0], "HKEY_LOCAL_MACHINE"));
            Assert.Equal((different, true, false), LookOf(tree, column.NodeAt(Contoso)!, "Contoso"));
            Assert.Equal((added, true, false), LookOf(tree, column.NodeAt(Extra)!, "Extra"));
            Assert.Equal((missing, true, true), LookOf(tree, column.NodeAt(Browser)!, "Browser"));

            Select(window, column, Extra, null);
            Assert.Equal((added, true, false), LookOf(GridOf(window, column), column.ValueRows[0], "New"));
            Select(window, FileColumns(vm)[0], Browser, null);
            Assert.Empty(column.ValueRows);
            Assert.Equal((normal, true, false), LookOf(GridOf(window, FileColumns(vm)[0]), FileColumns(vm)[0].ValueRows[0], "(Default)"));
            Select(window, column, Contoso, null);
            Assert.Equal((different, true, false), LookOf(GridOf(window, column), column.ValueRows[0], "3.0"));
        }
        vm.IsDark = true;
        window.Close();
    });

    // The values grid of a search column copies, but does not export: its rows come from several files.
    [Fact]
    public Task OnlyFileColumns_ExportValues() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        vm.SearchTerm = "Homepage";
        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        Pump(window);

        List<string?> MenuOf(ColumnViewModelBase column)
        {
            var grid = GridOf(window, column);
            grid.ContextMenu!.Open(grid);
            Pump(window);
            var items = grid.ContextMenu.Items.OfType<MenuItem>().Where(static item => item.IsVisible).Select(static item => item.Header as string).ToList();
            grid.ContextMenu.Close();
            return items;
        }
        Assert.Equal(["Copy Row(s)", "Copy Name", "Copy Data", "Export...", "Show in Registry Editor"], MenuOf(vm.Columns[0]));
        Assert.Equal(["Copy Row(s)", "Copy Name", "Copy Data", "Show in Registry Editor"], MenuOf(vm.Columns[2]));
        window.Close();
    });

    // Another key: no value stays selected; the default value (empty name) synchronizes like any other.
    [Fact]
    public Task ValueSelection_FollowsTheKey_AndTheDefaultValueSynchronizes() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        var columns = FileColumns(vm);
        Select(window, columns[0], Browser, "");
        Assert.Equal([""], vm.SelectedValueNames);
        Assert.Equal([""], ValuesOf(columns[1]));
        Assert.Equal("(Default)", columns[1].SelectedValueRows.Single().DisplayName);

        Select(window, columns[0], Contoso, null);
        Assert.Empty(vm.SelectedValueNames);
        Assert.All(columns, static c => Assert.Empty(c.SelectedValueRows));
        window.Close();
    });

    // A search column follows the value selection, and drives it.
    [Fact]
    public Task SearchColumn_FollowsAndDrivesTheValueSelection() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        vm.SearchTerm = "Homepage";
        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        Pump(window);
        var search = vm.Columns.OfType<SearchColumnViewModel>().Single();
        var columns = FileColumns(vm);
        Assert.Equal(Browser, vm.SelectedKeyPath);

        Select(window, columns[0], Browser, "HomepageLocation");
        Assert.Equal(["HomepageLocation"], ValuesOf(search));

        var searchGrid = GridOf(window, search);
        searchGrid.SelectedItem = null;
        Pump(window);
        Assert.Empty(vm.SelectedValueNames);
        searchGrid.SelectedItem = search.ValueRows.Single(r => r.Name == "HomepageLocation");
        Pump(window);
        Assert.Equal(["HomepageLocation"], vm.SelectedValueNames);
        Assert.Equal(["HomepageLocation"], ValuesOf(columns[1]));
        window.Close();
    });

    // A key that "Hide empty added nodes" removed is not selected from elsewhere either.
    [Fact]
    public Task HiddenEmptyAddedKey_IsNotSelectedFromASearch() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        vm.HideEmptyAddedNodes = true;
        Pump(window);
        var ws1 = FileColumns(vm)[1];
        Assert.Null(Find(ws1.Rows.Roots, Extra));

        vm.SearchTerm = "Extra";
        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        Pump(window);
        Assert.Equal(Extra, vm.SelectedKeyPath);
        Assert.Null(ws1.SelectedNode);
        Assert.Empty(ws1.ValueRows);
        window.Close();
    });

    // The Data column's width: the estimate picks the texts to measure, the result is exact.
    [Fact]
    public Task Widest_IsTheExactWidthOfTheWidestText() => Run(() =>
    {
        var random = new Random(7);
        const string letters = "iIl1.,WMm@%abcdefghXYZ 0x";
        var texts = Enumerable.Range(0, 300)
            .Select(_ => new string(Enumerable.Range(0, random.Next(1, 40)).Select(_ => letters[random.Next(letters.Length)]).ToArray()))
            .Append("first line\n" + new string('W', 30))
            .ToList();

        Assert.Equal(texts.Max(TextWidth.Measure), TextWidth.Widest(texts));
        Assert.Equal(TextWidth.Measure(new string('W', 30)), TextWidth.Measure("first line\n" + new string('W', 30)), 3);
        return Task.CompletedTask;
    });

    // An estimate counts the spaces: a sentence is not taken for narrower than twenty words that it is wider than.
    [Fact]
    public Task Estimate_CountsTheSpaces() => Run(() =>
    {
        const string sentence = "a b c d e f g h i j k l m n o p q r s t u v w x y z";
        foreach (var text in new[] { sentence, "a a", "The quick brown fox jumps over the lazy dog", "0x0000000a (10)" })
            Assert.Equal(TextWidth.Measure(text), TextWidth.Estimate(text), tolerance: TextWidth.Measure(text) / 50);

        var words = Enumerable.Repeat(new string('a', 30), 20).ToList();
        Assert.True(TextWidth.Measure(words[0]) < TextWidth.Measure(sentence));
        Assert.Equal(TextWidth.Measure(sentence), TextWidth.Widest([.. words, sentence]));
        return Task.CompletedTask;
    });

    // The Data column is as wide as its widest datum drawn in the grid's own font (Inter, bold).
    [Fact]
    public Task DataColumn_FitsTheWidestDatumAsDrawn() => Run(async () =>
    {
        var wide = Write("wide.reg", $"""
            [{Browser}]
            "Long"="0x0000000000001000 (4096) NotificationsAllowedForUrls_00001000 WWWWWWWWWW"
            "Short"="x"
            """);
        var (vm, window) = Open(_baseline, wide);
        await Compare(vm, window);
        var column = FileColumns(vm)[1];
        Select(window, column, Browser, null);

        var cell = GridOf(window, column)
            .GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == column.ValueRows.Single(r => r.Name == "Long").DisplayValue);
        var probe = new TextBlock
        {
            Text = cell.Text,
            FontFamily = cell.FontFamily,
            FontSize = cell.FontSize,
            FontWeight = Avalonia.Media.FontWeight.Bold,
            FontFeatures = cell.FontFeatures,
            Padding = cell.Padding,
        };
        probe.Measure(Size.Infinity);
        Assert.InRange(column.DataColumnWidth.Value, probe.DesiredSize.Width, probe.DesiredSize.Width + 8);
        window.Close();
    });

    // A search column follows the value selection only while it shows the key selected elsewhere, and
    // a value picked there takes the columns to its key first.
    [Fact]
    public Task SearchColumn_KeepsValuesToTheirKey() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        vm.SearchTerm = "Homepage";
        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        Pump(window);
        var search = vm.Columns.OfType<SearchColumnViewModel>().Single();
        var columns = FileColumns(vm);

        Select(window, columns[0], Contoso, "Version");
        Assert.Empty(search.SelectedValueRows);

        var searchGrid = GridOf(window, search);
        searchGrid.SelectedItem = search.ValueRows.Single(r => r.Name == "HomepageLocation");
        Pump(window);
        Assert.Equal(Browser, vm.SelectedKeyPath);
        Assert.Equal(["HomepageLocation"], vm.SelectedValueNames);
        Assert.Equal(Browser, columns[0].SelectedNode?.Path);
        Assert.Equal(["HomepageLocation"], ValuesOf(columns[1]));
        window.Close();
    });

    // A comparison made again keeps the selection, and the search columns where they are: one opened
    // while the columns are built stays after them, one closed meanwhile stays closed.
    [Fact]
    public Task ComparingAgain_KeepsSelectionAndSearchColumns() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        Select(window, FileColumns(vm)[0], Browser, "HomepageLocation");

        await vm.HandleDroppedPathsAsync([_ws2]);
        await Idle(vm, window);
        Assert.Equal(3, FileColumns(vm).Count);
        Assert.Equal(Browser, vm.SelectedKeyPath);
        Assert.Equal(Browser, FileColumns(vm)[0].SelectedNode?.Path);
        Assert.Equal(Browser, FileColumns(vm)[1].SelectedNode?.Path);
        Assert.Null(FileColumns(vm)[2].SelectedNode);   // ws2.reg: identical there, hidden by Show only changes
        Assert.Equal(["HomepageLocation"], ValuesOf(FileColumns(vm)[1]));

        var running = vm.CompareCommand.ExecuteAsync(null);
        vm.SearchTerm = "Version";
        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        await running;
        await Idle(vm, window);
        Assert.All(vm.Columns.Take(3), static c => Assert.IsType<FileColumnViewModel>(c));
        Assert.IsType<SearchColumnViewModel>(vm.Columns[3]);

        running = vm.CompareCommand.ExecuteAsync(null);
        vm.RemoveColumn(vm.Columns.OfType<SearchColumnViewModel>().Single());
        await running;
        await Idle(vm, window);
        Assert.Empty(vm.Columns.OfType<SearchColumnViewModel>());
        Assert.Equal(3, FileColumns(vm).Count);
        window.Close();
    });

    // Files dropped while a comparison runs: their load messages stay beside the count of the replay.
    [Fact]
    public Task LoadProblems_SurviveAReplay() => Run(async () =>
    {
        var empty = Write("empty2.reg", "");
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);

        var running = vm.CompareCommand.ExecuteAsync(null);
        await vm.HandleDroppedPathsAsync([empty, _ws2]);
        await running;
        await Idle(vm, window);
        Assert.StartsWith("Compared files = 4", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains($"No registry key in: {empty}", vm.StatusText, StringComparison.Ordinal);
        window.Close();
    });

    // A file without keys is loaded and said so; the comparison keeps that beside its count.
    [Fact]
    public Task LoadProblems_StayAfterTheComparison() => Run(async () =>
    {
        var empty = Write("empty.reg", "");
        var vm = new MainWindowViewModel();
        var window = new MainWindow { DataContext = vm, Width = 1600, Height = 900 };
        window.Show();
        await vm.OpenAtStartAsync([_baseline, _ws1, empty]);
        await Idle(vm, window);

        Assert.StartsWith("Compared files = 3", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains($"No registry key in: {empty}", vm.StatusText, StringComparison.Ordinal);
        window.Close();
    });

    // The arrow keys move in the key tree as in a tree: Right opens a key, then goes to its first child;
    // Left goes to the parent, or closes an open key; Up / Down go on from the row reached.
    [Fact]
    public Task ArrowKeys_MoveInTheTree() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        vm.CollapseAllCommand.Execute(null);
        Pump(window);
        var column = FileColumns(vm)[0];
        var list = TreeOf(window, column);
        var hive = column.Rows[0];
        list.SelectedItem = hive;
        Pump(window);
        list.ContainerFromItem(hive)!.Focus(NavigationMethod.Directional);

        Press(window, PhysicalKey.ArrowRight);
        Assert.True(hive.IsExpanded);
        Assert.Same(hive, column.SelectedNode);
        Press(window, PhysicalKey.ArrowRight);
        Assert.Equal(@"HKEY_LOCAL_MACHINE\SOFTWARE", column.SelectedNode!.Path);
        Press(window, PhysicalKey.ArrowRight);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal(Contoso, column.SelectedNode!.Path);
        Assert.Same(column.SelectedNode, list.SelectedItem);
        Press(window, PhysicalKey.ArrowLeft);
        Assert.Equal(@"HKEY_LOCAL_MACHINE\SOFTWARE", column.SelectedNode!.Path);
        Press(window, PhysicalKey.ArrowLeft);
        Assert.False(column.SelectedNode!.IsExpanded);
        Press(window, PhysicalKey.ArrowUp);
        Assert.Same(hive, column.SelectedNode);
        window.Close();
    });

    // A Ctrl+click on the selected key clears the list's selection while the columns keep the key: the
    // list selects it again.
    [Fact]
    public Task DeselectingTheSelectedKey_SelectsItAgain() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        var column = FileColumns(vm)[0];
        Select(window, column, Browser, null);
        var list = TreeOf(window, column);

        list.SelectedItem = null;
        Pump(window);
        Assert.Equal(Browser, column.SelectedNode!.Path, ignoreCase: true);
        Assert.Same(column.SelectedNode, list.SelectedItem);
        window.Close();
    });

    // A key whose parent is collapsed keeps its selection in the column, hidden: the list selects no
    // row (the tree menu then has nothing to act on).
    [Fact]
    public Task HiddenSelectedKey_SelectsNoRow() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        var column = FileColumns(vm)[0];
        Select(window, column, Browser, null);
        var list = TreeOf(window, column);

        column.SelectedNode!.Parent!.IsExpanded = false;
        Pump(window);
        Assert.Null(list.SelectedItem);
        Assert.Equal(Browser, column.SelectedNode!.Path, ignoreCase: true);
        window.Close();
    });

    // The key tree is as wide as its widest row, not as the widest on screen: its horizontal scrolling
    // stays the same while it scrolls up and down.
    [Fact]
    public Task TreeWidth_StaysTheSame_WhileScrolling() => Run(async () =>
    {
        var deep = string.Join("\\", Enumerable.Range(0, 10).Select(static i => $"Key{i}")) + "\\" + new string('W', 80);
        var keys = $"[HKEY_CURRENT_USER\\A\\{deep}]\n\"v\"=\"1\"\n"
            + string.Concat(Enumerable.Range(0, 400).Select(static i => $"[HKEY_CURRENT_USER\\Z\\K{i:000}]\n\"v\"=\"1\"\n"));
        var a = Write("wide-a.reg", keys);
        var b = Write("wide-b.reg", keys.Replace("\"v\"=\"1\"", "\"v\"=\"2\"", StringComparison.Ordinal));
        var (vm, window) = Open(a, b);
        await Compare(vm, window);
        vm.ExpandAllCommand.Execute(null);
        Pump(window);
        var column = FileColumns(vm)[0];
        var list = TreeOf(window, column);
        var scroller = list.GetVisualDescendants().OfType<ScrollViewer>().First();

        var width = scroller.Extent.Width;
        Assert.True(width > scroller.Viewport.Width);
        list.ScrollIntoView(column.Rows[^1]);
        Pump(window);
        Assert.Equal(width, scroller.Extent.Width);
        window.Close();
    });

    // A file dropped before the first comparison, or a single file on the command line: "Loading…" does
    // not stay in the status bar.
    [Fact]
    public Task LoadWithoutAComparison_LeavesNoLoadingText() => Run(async () =>
    {
        var (vm, window) = Open();
        await vm.HandleDroppedPathsAsync([_baseline]);
        await Idle(vm, window);
        Assert.Single(vm.LoadedFiles);
        Assert.DoesNotContain("Loading", vm.StatusText, StringComparison.Ordinal);
        window.Close();

        var (single, singleWindow) = Open();
        await single.OpenAtStartAsync([_ws1]);
        await Idle(single, singleWindow);
        Assert.DoesNotContain("Loading", single.StatusText, StringComparison.Ordinal);
        singleWindow.Close();
    });

    // In a values grid the arrow keys move the selected row, and the other columns follow it.
    [Fact]
    public Task ArrowKeys_InTheValuesGrid_MoveOneSelectedRow() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        var columns = FileColumns(vm);
        Select(window, columns[0], Browser, "");
        var grid = GridOf(window, columns[0]);
        grid.ContainerFromItem(grid.SelectedItem!)!.Focus(NavigationMethod.Directional);

        Press(window, PhysicalKey.ArrowDown);
        Assert.Single(grid.SelectedItems!);
        Assert.Equal(["HomepageLocation"], ValuesOf(columns[0]));
        Assert.Equal(["HomepageLocation"], ValuesOf(columns[1]));
        Press(window, PhysicalKey.ArrowDown);
        Press(window, PhysicalKey.ArrowUp);
        Assert.Single(grid.SelectedItems!);
        Assert.Equal(["HomepageLocation"], ValuesOf(columns[0]));
        window.Close();
    });

    // With the selected key hidden under a closed branch, Left and Right first go to that branch.
    [Fact]
    public Task ArrowKeys_WithTheSelectedKeyHidden_GoToItsBranch() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        var column = FileColumns(vm)[0];
        Select(window, column, Browser, null);
        var list = TreeOf(window, column);
        var contoso = column.SelectedNode!.Parent!;
        contoso.IsExpanded = false;
        Pump(window);
        list.ContainerFromItem(contoso)!.Focus(NavigationMethod.Directional);

        Press(window, PhysicalKey.ArrowLeft);
        Assert.Same(contoso, column.SelectedNode);
        Assert.Same(contoso, list.SelectedItem);
        Assert.False(contoso.IsExpanded);
        window.Close();
    });

    // A file dropped again while a comparison runs: the message stays beside the comparison's count.
    [Fact]
    public Task LoadMessage_DuringAComparison_StaysBesideItsCount() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        var running = vm.CompareCommand.ExecuteAsync(null);
        await vm.HandleDroppedPathsAsync([_baseline]);
        await running;
        await Idle(vm, window);
        Assert.StartsWith("Compared files = 2", vm.StatusText, StringComparison.Ordinal);
        Assert.Contains("Ignored (already added)", vm.StatusText, StringComparison.Ordinal);
        window.Close();
    });

    // Every file removed while a comparison runs: the count of an earlier comparison does not stay.
    [Fact]
    public Task RemovingEveryFileDuringAComparison_LeavesNoCount() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        var running = vm.CompareCommand.ExecuteAsync(null);
        vm.RemoveLoadedFile(vm.LoadedFiles[1]);
        vm.RemoveLoadedFile(vm.LoadedFiles[0]);
        await running;
        await Idle(vm, window);
        Assert.Empty(vm.LoadedFiles);
        Assert.DoesNotContain("Compared files = 2", vm.StatusText, StringComparison.Ordinal);
        window.Close();
    });

    // A message about a file is not told any more once that file is removed.
    [Fact]
    public Task RemovedFile_TakesItsMessageAway() => Run(async () =>
    {
        var empty = Write("empty3.reg", "");
        var (vm, window) = Open(_baseline, _ws1);
        await vm.HandleDroppedPathsAsync([empty]);
        await Idle(vm, window);
        Assert.Contains("No registry key in", vm.StatusText, StringComparison.Ordinal);

        vm.RemoveLoadedFile(vm.LoadedFiles.Single(f => f.File.Path == empty));
        await Compare(vm, window);
        Assert.Equal("Compared files = 2   |   2 keys differ (F3: next, Shift+F3: previous)", vm.StatusText);
        window.Close();
    });

    // Every control that takes the focus says what it is to a screen reader, and every row what it shows: never
    // the name of a class. What the color of a row says is said too.
    [Fact]
    public Task EveryControlAndRow_HasAName() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        vm.SearchTerm = "contoso";
        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        var column = FileColumns(vm)[1];
        Select(window, column, Browser, "HomepageLocation");

        static string NameOf(Control control) => ControlAutomationPeer.CreatePeerForElement(control).GetName();
        // The box of a drop-down list and the grips say nothing: they are parts of a control, or left to the mouse.
        var controls = window.GetVisualDescendants().OfType<Control>()
            .Where(static control => control is { Focusable: true, IsEffectivelyVisible: true } and not (ListBox or Thumb)).ToList();
        Assert.NotEmpty(controls);
        Assert.All(controls, static control =>
        {
            Assert.NotEqual("", NameOf(control));
            Assert.DoesNotContain("RegCompare.", NameOf(control));
        });

        static List<string> RowsOf(ListBox list) => list.GetVisualDescendants().OfType<ListBoxItem>().Select(NameOf).ToList();
        Assert.Equal(["HKEY_LOCAL_MACHINE", "SOFTWARE", "Contoso", "Browser, different", "Extra, added"], RowsOf(TreeOf(window, column)));
        Assert.Equal(["(Default), SZ, w, different", "HomepageLocation, SZ, https://example.com, different"], RowsOf(GridOf(window, column)));
        window.Close();
    });

    // The keyboard finds a file in the Reference list by its first letters.
    [Fact]
    public Task TypingInTheReferenceList_FindsAFile() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1, _ws2);
        window.GetVisualDescendants().OfType<ComboBox>().Single().Focus();
        Pump(window);
        window.KeyTextInput("ws2");
        await Idle(vm, window);
        Assert.Equal("ws2.reg", vm.ReferenceFile!.ToString());
        window.Close();
    });

    // A search column past the edge of the window is scrolled to. One that fits moves nothing, and nothing moves
    // later either, when the columns come to overflow.
    [Fact]
    public Task SearchColumn_IsScrolledTo_WhenItDoesNotFit() => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1);
        await Compare(vm, window);
        var scroller = window.FindControl<ScrollViewer>("ColumnsScroller")!;
        vm.SearchTerm = "contoso";

        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        await Idle(vm, window);
        Assert.Equal((0, 0), (scroller.ScrollBarMaximum.X, scroller.Offset.X));

        window.Width = 900;
        Pump(window);
        Assert.True(scroller.ScrollBarMaximum.X > 0);
        Assert.Equal(0, scroller.Offset.X);

        await vm.AddSearchColumnCommand.ExecuteAsync(null);
        await Idle(vm, window);
        Assert.Equal(scroller.ScrollBarMaximum.X, scroller.Offset.X);
        window.Close();
    });

    // The search box shows that it has the focus: its border is thicker then.
    [Fact]
    public Task SearchBox_ShowsItsFocus() => Run(() =>
    {
        var (_, window) = Open();
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(static box => AutomationProperties.GetName(box) == "Search");
        var border = box.GetVisualDescendants().OfType<Border>().Single(static part => part.Name == "PART_BorderElement");
        var before = border.BorderThickness.Left;
        box.Focus();
        Pump(window);
        Assert.True(border.BorderThickness.Left > before);
        window.Close();
        return Task.CompletedTask;
    });

    // Three files fit in the list, whatever the scale of the screen: its scroll bar comes with the fourth.
    [Theory]
    [InlineData(1)]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    [InlineData(2)]
    public Task ThreeFiles_FitInTheList(double scale) => Run(async () =>
    {
        var (vm, window) = Open(_baseline, _ws1, _ws2);
        window.SetRenderScaling(scale);
        await Idle(vm, window);
        var list = window.GetVisualDescendants().OfType<ItemsControl>().First(list => list.ItemsSource == vm.LoadedFiles).FindAncestorOfType<ScrollViewer>()!;
        Assert.True(list.Extent.Height <= list.Viewport.Height, $"{list.Extent.Height} in {list.Viewport.Height}");
        window.Close();
    });
}
