using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using RegCompare.ViewModels;
using RegCompare.Views;
using Xunit;

namespace RegCompare.Tests;

/// <summary>What is selected, by the mouse and the keyboard, and how the columns follow one another.</summary>
[Collection("Headless")]
public sealed class SelectionTests(HeadlessSession headless) : WindowTestBase(headless)
{
    /// <summary>Two files whose key Browser has six values, all different, and a third one like the first.</summary>
    private async Task<(MainWindowViewModel Vm, MainWindow Window)> OpenSixValuesAsync()
    {
        string File(string name, string data) =>
            Write(name, $"[{Browser}]\n" + string.Concat(Enumerable.Range(0, 6).Select(i => $"\"v{i}\"=\"{data}\"\n")));
        var (vm, window) = Open(File("a.reg", "a"), File("b.reg", "b"), File("c.reg", "a"));
        await Compare(vm, window);
        return (vm, window);
    }

    // A click selects one value, wherever the one before was; Ctrl and Shift select several. A right-click keeps the
    // selection it falls on, and replaces it elsewhere. The other columns select the same values.
    [Fact]
    public Task Clicks_SelectTheSameValuesInEveryColumn() => Run(async () =>
    {
        var (vm, window) = await OpenSixValuesAsync();
        var columns = FileColumns(vm);
        Click(window, TreeOf(window, columns[0]), columns[0].NodeAt(Browser)!);

        void ClickOn(int column, int value, RawInputModifiers keys = RawInputModifiers.None, MouseButton button = MouseButton.Left) =>
            Click(window, GridOf(window, columns[column]), columns[column].ValueRows[value], keys, button);
        void Expect(params string[] names)
        {
            foreach (var column in columns.Take(2))
            {
                Assert.Equal(names, ValuesOf(column).Order());
                Assert.Equal(names, GridOf(window, column).Selection.SelectedItems.Select(static row => ((ValueRowViewModel)row!).Name));
            }
        }

        ClickOn(0, 1);
        Expect("v1");
        ClickOn(0, 3);
        Expect("v3");
        ClickOn(0, 5, RawInputModifiers.Control);
        Expect("v3", "v5");
        ClickOn(0, 3, RawInputModifiers.Control);
        Expect("v5");
        ClickOn(1, 2);
        Expect("v2");
        ClickOn(1, 4, RawInputModifiers.Shift);
        Expect("v2", "v3", "v4");
        ClickOn(1, 3, button: MouseButton.Right);
        Expect("v2", "v3", "v4");
        GridOf(window, columns[1]).ContextMenu!.Close();
        ClickOn(1, 0, button: MouseButton.Right);
        Expect("v0");
        window.Close();
    });

    // The counter is that of the selected key in the file, even one that "Show only changes" hides.
    [Fact]
    public Task TheCounter_IsThatOfTheFile_WhateverTheTreeShows() => Run(async () =>
    {
        var (vm, window) = await OpenSixValuesAsync();
        var columns = FileColumns(vm);
        Click(window, TreeOf(window, columns[0]), columns[0].NodeAt(Browser)!);
        Assert.Null(columns[2].SelectedNode);
        Assert.All(columns, static column => Assert.EndsWith("Values in selected key: 6", column.StatusText));
        window.Close();
    });

    // Page Down and Page Up take the selection along, and the focus: the arrows go on from there. In a grid, Shift
    // selects what is on the way.
    [Fact]
    public Task PageKeys_MoveTheSelection() => Run(async () =>
    {
        string File(string name, string data) => Write(name, string.Concat(Enumerable.Range(0, 80).Select(i => $"[{Contoso}\\K{i:00}]\n\"v\"=\"{data}\"\n"))
            + $"[{Contoso}\\Z]\n" + string.Concat(Enumerable.Range(0, 80).Select(i => $"\"v{i:00}\"=\"{data}\"\n")));
        var (vm, window) = Open(File("a.reg", "a"), File("b.reg", "b"));
        await Compare(vm, window);
        var column = FileColumns(vm)[0];
        var tree = TreeOf(window, column);
        int Row() => column.Rows.IndexOf(column.SelectedNode!);

        Click(window, tree, column.Rows[5]);
        Press(window, PhysicalKey.PageDown);
        var page = Row() - 5;
        Assert.InRange(page, 5, 40);
        Assert.Same(column.SelectedNode, tree.SelectedItem);
        Press(window, PhysicalKey.ArrowDown);
        Assert.Equal(5 + page + 1, Row());
        Press(window, PhysicalKey.PageUp);
        Assert.Equal(6, Row());
        Press(window, PhysicalKey.PageUp);
        Assert.Equal(0, Row());

        Click(window, tree, column.NodeAt($@"{Contoso}\Z")!);
        Click(window, GridOf(window, column), column.ValueRows[2]);
        Press(window, PhysicalKey.PageDown);
        var row = Assert.Single(column.SelectedValueRows);
        Assert.True(column.ValueRows.IndexOf(row) > 7);
        Press(window, PhysicalKey.PageUp, RawInputModifiers.Shift);
        Assert.Equal(column.ValueRows.Skip(2).Take(column.ValueRows.IndexOf(row) - 1).Select(static row => row.Name), ValuesOf(column).Order());
        Assert.Equal(ValuesOf(column).Order(), ValuesOf(FileColumns(vm)[1]).Order());

        // The other grids scroll to the value picked: its row is on screen there too.
        var follower = GridOf(window, FileColumns(vm)[1]);
        Assert.Null(follower.ContainerFromIndex(70));
        Click(window, GridOf(window, column), column.ValueRows[70]);
        Assert.NotNull(follower.ContainerFromIndex(70));
        window.Close();
    });

    // The commands of the grid's menu are for selected values: grayed out when there is none. That of a search is for
    // the keys found, not for the row of a file.
    [Fact]
    public Task TheMenus_AreGrayedOut_WithoutASelection() => Run(async () =>
    {
        var (vm, window) = await OpenSixValuesAsync();
        List<string> Enabled(ListBox list)
        {
            list.ContextMenu!.Open(list);
            Pump(window);
            var enabled = list.ContextMenu.Items.OfType<MenuItem>().Where(static item => item.IsEffectivelyEnabled).Select(static item => (string)item.Header!).ToList();
            list.ContextMenu.Close();
            return enabled;
        }
        var column = FileColumns(vm)[0];
        Assert.Empty(Enabled(TreeOf(window, column)));
        Click(window, TreeOf(window, column), column.NodeAt(Browser)!);
        Assert.Equal(["Copy Full Path", "Copy Row", "Export...", "Show in Registry Editor"], Enabled(TreeOf(window, column)));
        Assert.Empty(Enabled(GridOf(window, column)));
        Click(window, GridOf(window, column), column.ValueRows[0]);
        Assert.Equal(["Copy Row(s)", "Copy Name", "Copy Data", "Export...", "Show in Registry Editor"], Enabled(GridOf(window, column)));

        var search = await Search(vm, window, "Browser");
        Assert.Equal(["Copy Full Path", "Show in Registry Editor"], Enabled(TreeOf(window, search)));
        Click(window, TreeOf(window, search), search.Rows[0]);
        Assert.Equal(["Copy Full Path"], Enabled(TreeOf(window, search)));
        window.Close();
    });

    /// <summary>A reference, a file that differs from it in every way, and one where only a key of the first does.</summary>
    private async Task<(MainWindowViewModel Vm, MainWindow Window)> OpenEveryDifferenceAsync()
    {
        static string Key(string name, string values) => $"[{Contoso}\\{name}]\n{values}\n";
        var (vm, window) = Open(
            Write("ref.reg", Key("Browser", "\"Home\"=\"intranet\"\n\"Proxy\"=\"none\"\n\"Same\"=\"s\"") + Key("Old", "\"v\"=\"1\"") + Key("Printing", "\"Printer\"=\"Floor 2\"") + Key("Update", "") + Key("Update\\Ring", "\"Ring\"=\"Slow\"")),
            Write("one.reg", Key("Agent", "\"Port\"=\"1\"\n\"Server\"=\"a\"") + Key("Browser", "\"Home\"=\"www\"\n\"Proxy\"=\"auto\"\n\"Same\"=\"s\"") + Key("Printing", "\"Printer\"=\"Floor 2\"") + Key("Update", "") + Key("Update\\Ring", "\"Ring\"=\"Fast\"")),
            Write("two.reg", Key("Browser", "\"Home\"=\"intranet\"\n\"Proxy\"=\"none\"\n\"Same\"=\"s\"") + Key("Old", "\"v\"=\"1\"") + Key("Printing", "\"Printer\"=\"Floor 3\"") + Key("Update", "") + Key("Update\\Ring", "\"Ring\"=\"Slow\"")));
        await Compare(vm, window);
        return (vm, window);
    }

    /// <summary>Where the selection is, "Browser/Home", and what the status bar says.</summary>
    private static string Place(MainWindowViewModel vm) =>
        $"{vm.SelectedKeyPath?[(Contoso.Length + 1)..]}{string.Concat(vm.SelectedValueNames.Select(static name => "/" + name))}: {vm.StatusText}";

    // F3 goes from one difference to the next in the column in use, as deep as it is: a value, or a key that only one of
    // the two files has. Every column shows it. Shift+F3 comes back the same way; neither goes round.
    [Fact]
    public Task F3_GoesFromOneDifferenceToTheNext() => Run(async () =>
    {
        var (vm, window) = await OpenEveryDifferenceAsync();
        var columns = FileColumns(vm);
        string[] stops =
        [
            "Agent: Difference 1 of 4 in one.reg",
            "Browser/Home: Difference 2 of 4 in one.reg   |   value 1 of 2",
            "Browser/Proxy: Difference 2 of 4 in one.reg   |   value 2 of 2",
            "Old: Difference 3 of 4 in one.reg",
            "Update\\Ring/Ring: Difference 4 of 4 in one.reg",
        ];
        vm.CollapseAllCommand.Execute(null);
        Pump(window);
        foreach (var stop in stops)
        {
            Press(window, PhysicalKey.F3);
            Assert.Equal(stop, Place(vm));
            foreach (var column in columns) Assert.Equal(vm.SelectedValueNames.Where(name => column.ValueRows.Any(row => row.Name == name)), ValuesOf(column));
        }
        Press(window, PhysicalKey.F3);
        Assert.Equal("Update\\Ring/Ring: No other difference below", Place(vm));
        foreach (var stop in stops.Reverse().Skip(1))
        {
            Press(window, PhysicalKey.F3, RawInputModifiers.Shift);
            Assert.Equal(stop, Place(vm));
        }
        Press(window, PhysicalKey.F3, RawInputModifiers.Shift);
        Assert.Equal("Agent: No other difference above", Place(vm));

        // From a key chosen by hand, in the reference: its own keys, for what differs in any file.
        Click(window, TreeOf(window, columns[0]), columns[0].NodeAt($@"{Contoso}\Browser")!);
        Assert.Equal("Browser: Compared files = 3   |   5 keys differ (F3: next, Shift+F3: previous)", Place(vm));
        Click(window, GridOf(window, columns[0]), columns[0].ValueRows.Single(static row => row.Name == "Proxy"));
        foreach (var stop in new[] { "Old: Difference 2 of 4 in ref.reg", "Printing/Printer: Difference 3 of 4 in ref.reg" })
        {
            Press(window, PhysicalKey.F3);
            Assert.Equal(stop, Place(vm));
        }
        window.Close();
    });

    // F3 stays in the column in use, even when another comparison has made it again.
    [Fact]
    public Task F3_StaysInTheColumnInUse() => Run(async () =>
    {
        var (vm, window) = await OpenEveryDifferenceAsync();
        Click(window, TreeOf(window, FileColumns(vm)[2]), FileColumns(vm)[2].NodeAt($@"{Contoso}\Printing")!);
        await Compare(vm, window);
        window.FindControl<TextBox>("SearchBox")!.Focus();
        Press(window, PhysicalKey.F3);
        Assert.Equal("Printing/Printer: Difference 1 of 1 in two.reg", Place(vm));

        // A search closed is forgotten: back to the first file compared.
        var search = await Search(vm, window, "slow");
        Assert.Equal("Update\\Ring/Ring: Result 1 of 2 for slow", Place(vm));
        vm.RemoveColumn(search);
        Pump(window);
        Press(window, PhysicalKey.F3, RawInputModifiers.Shift);
        Assert.Equal("Old: Difference 3 of 4 in one.reg", Place(vm));
        window.Close();
    });

    // Files alike: there is nothing to go to, and the status bar says so.
    [Fact]
    public Task F3_WithoutADifference_SaysSo() => Run(async () =>
    {
        var (vm, window) = Open(Write("a.reg", $"[{Browser}]\n\"v\"=\"1\""), Write("b.reg", $"[{Browser}]\n\"v\"=\"1\""));
        await Compare(vm, window);
        Assert.Equal("Compared files = 2   |   No difference", vm.StatusText);
        Press(window, PhysicalKey.F3);
        Assert.Equal("No difference in b.reg", vm.StatusText);
        window.Close();
    });

    // Ctrl+F goes to the search box. Enter finds the first result, and the arrows go on from there; every column shows
    // the value found. F3 goes from one to the next.
    [Fact]
    public Task ASearch_ShowsWhatItFinds_InEveryColumn() => Run(async () =>
    {
        var (vm, window) = await OpenEveryDifferenceAsync();
        vm.ShowOnlyChanges = false;
        Pump(window);
        Press(window, PhysicalKey.F, RawInputModifiers.Control);
        window.KeyTextInput("floor");
        Press(window, PhysicalKey.Enter);
        for (var i = 0; i < 400 && !vm.Columns.Any(static column => column.IsSearch); i++) await Task.Delay(5);
        await Idle(vm, window);

        var search = (SearchColumnViewModel)vm.Columns[^1];
        Assert.Equal("Printing/Printer: Result 1 of 3 for floor", Place(vm));
        Assert.All(vm.Columns, static column => Assert.Equal(["Printer"], ValuesOf(column)));
        Assert.Equal(search.Rows[1], (window.FocusManager!.GetFocusedElement() as Control)?.DataContext);
        Press(window, PhysicalKey.F3);
        Assert.Equal("Printing/Printer: Result 2 of 3 for floor", Place(vm));
        Click(window, TreeOf(window, search), search.Rows[^1]);
        Assert.Equal(["Printer"], ValuesOf(FileColumns(vm)[0]));
        Press(window, PhysicalKey.F3);
        Assert.Equal("Printing/Printer: No other result below", Place(vm));

        // Nothing found: the text stays in hand, to be corrected.
        Press(window, PhysicalKey.F, RawInputModifiers.Control);
        window.KeyTextInput("nowhere");
        Press(window, PhysicalKey.Enter);
        for (var i = 0; i < 400 && vm.Columns.Count(static column => column.IsSearch) < 2; i++) await Task.Delay(5);
        await Idle(vm, window);
        Assert.Equal("No result for nowhere", vm.StatusText);
        Assert.Equal("nowhere", (window.FocusManager!.GetFocusedElement() as TextBox)?.Text);
        window.Close();
    });

    // Ctrl+C copies what is selected where the keyboard is: the full path of a key or of a file, or rows of values.
    [Fact]
    public Task CtrlC_CopiesWhatIsSelected() => Run(async () =>
    {
        var (vm, window) = await OpenEveryDifferenceAsync();
        async Task<string?> Copied()
        {
            await window.Clipboard!.ClearAsync();
            Press(window, PhysicalKey.C, RawInputModifiers.Control);
            return await window.Clipboard!.TryGetTextAsync();
        }
        var column = FileColumns(vm)[1];
        Click(window, TreeOf(window, column), column.NodeAt($@"{Contoso}\Browser")!);
        Assert.Equal($@"{Contoso}\Browser", await Copied());
        Click(window, GridOf(window, column), column.ValueRows[0]);
        Click(window, GridOf(window, column), column.ValueRows[1], RawInputModifiers.Shift);
        Assert.Equal("Home\tSZ\twww\nProxy\tSZ\tauto", await Copied());

        var search = await Search(vm, window, "floor");
        Click(window, TreeOf(window, search), search.Rows[0]);
        Assert.Equal(PathOf("ref.reg"), await Copied());
        Click(window, TreeOf(window, search), search.Rows[1]);
        Assert.Equal($@"{Contoso}\Printing", await Copied());
        window.Close();
    });

    // An empty grid says why, in red when the file lacks a key of the reference.
    [Fact]
    public Task AnEmptyGrid_SaysWhy() => Run(async () =>
    {
        var (vm, window) = await OpenEveryDifferenceAsync();
        var columns = FileColumns(vm);
        void Expect(int from, string key, params string[] said)
        {
            Click(window, TreeOf(window, columns[from]), columns[from].NodeAt($@"{Contoso}\{key}")!);
            Assert.Equal(said, columns.Select(static column => column.EmptyText + (column.IsKeyMissing ? " (red)" : "")));
            Assert.All(columns, static column => Assert.Equal(column.ValueRows.Count == 0, column.EmptyText.Length > 0));
        }
        Assert.All(columns, static column => Assert.Equal("", column.EmptyText));
        Expect(0, "Browser", "", "", "Same values as the reference");
        Expect(0, "Old", "", "Key not in this file (red)", "Same values as the reference");
        Expect(1, "Agent", "Key not in this file", "", "Key not in this file");
        Expect(0, "Update", "No value in this key", "No value in this key", "No value in this key");

        vm.HideEmptyAddedNodes = true;
        await Search(vm, window, "server");
        Assert.Equal(["Key not in this file", "Key hidden by “Hide empty added nodes”", "Key not in this file"], columns.Select(static column => column.EmptyText));
        window.Close();
    });

    // Whatever the user does, in any order, every column shows the selected key and values, as far as it has them.
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public Task WhateverIsDone_TheColumnsStayInStep(int seed) => Run(async () =>
    {
        var (vm, window) = Open(RandomFile("a.reg", 10), RandomFile("b.reg", 20), RandomFile("c.reg", 30));
        await Compare(vm, window);
        var random = new Random(seed);
        T Any<T>(IReadOnlyList<T> of) => of[random.Next(of.Count)];

        for (var step = 0; step < 100; step++)
        {
            var done = await DoAnythingAsync();
            foreach (var column in vm.Columns) AssertInStep(column, $"step {step}, {done}");
        }
        window.Close();

        async Task<string> DoAnythingAsync()
        {
            var column = vm.Columns.Count > 0 ? Any(vm.Columns) : null;
            var keys = Any<RawInputModifiers>([RawInputModifiers.None, RawInputModifiers.None, RawInputModifiers.None, RawInputModifiers.Control, RawInputModifiers.Shift]);
            var button = random.Next(6) == 0 ? MouseButton.Right : MouseButton.Left;
            switch (random.Next(16))
            {
                case < 4 when column is FileColumnViewModel { Rows.Count: > 0 } file:
                    Click(window, TreeOf(window, file), Any(file.Rows), keys, button);
                    return $"a click on a key ({keys} {button})";
                case 4 when column is SearchColumnViewModel search:
                    Click(window, TreeOf(window, search), Any(search.Rows));
                    return "a click on a result";
                case < 8 when column is { ValueRows.Count: > 0 }:
                    Click(window, GridOf(window, column), Any(column.ValueRows), keys, button);
                    return $"a click on a value ({keys} {button})";
                case 8 or 9:
                    var key = Any<PhysicalKey>([PhysicalKey.ArrowUp, PhysicalKey.ArrowDown, PhysicalKey.ArrowLeft, PhysicalKey.ArrowRight,
                        PhysicalKey.Home, PhysicalKey.End, PhysicalKey.PageUp, PhysicalKey.PageDown, PhysicalKey.Tab, PhysicalKey.F3, PhysicalKey.F3]);
                    Press(window, key, keys);
                    return $"{keys} {key}";
                case 10 or 11 when column is FileColumnViewModel { SelectedNode: { } selected }:
                    // A branch above the selected key, closed then opened again, or the other way round.
                    while (selected.Parent is { } parent && random.Next(2) == 0) selected = parent;
                    for (var twice = 0; twice < 2; twice++) { selected.IsExpanded = !selected.IsExpanded; Pump(window); }
                    return "a branch closed and opened";
                case 12:
                    if (random.Next(2) == 0) vm.ShowOnlyChanges = !vm.ShowOnlyChanges;
                    else vm.HideEmptyAddedNodes = !vm.HideEmptyAddedNodes;
                    Pump(window);
                    return "a filter";
                case 13:
                    (random.Next(2) == 0 ? vm.ExpandAllCommand : vm.CollapseAllCommand).Execute(null);
                    Pump(window);
                    return "every branch opened or closed";
                case 14 when vm.Columns.Count < 5:
                    await Search(vm, window, Any<string>(["K0", "other", "v03", "nothing"]));
                    return "a search";
                case 14:
                    vm.RemoveColumn(vm.Columns.Last(static column => column.IsSearch));
                    Pump(window);
                    return "a search closed";
                default:
                    if (random.Next(2) == 0) vm.ReferenceFile = Any(vm.LoadedFiles);
                    else Any(vm.LoadedFiles).IsChecked ^= true;
                    await Idle(vm, window);
                    return "another comparison";
            }
        }

        void AssertInStep(ColumnViewModelBase column, string when)
        {
            var path = vm.SelectedKeyPath;
            var shown = GridOf(window, column).Selection.SelectedItems.Cast<ValueRowViewModel>().ToHashSet();
            Assert.True(shown.SetEquals(column.SelectedValueRows), $"The grid of {column.Title} selects other values, {when}");
            if (column is not FileColumnViewModel file) return;

            var node = path is null ? null : file.NodeAt(path);
            Assert.True(file.SelectedNode == node, $"{column.Title} selects another key, {when}");
            var row = node;
            for (var above = node?.Parent; above is not null; above = above.Parent) row = above.IsExpanded ? row : null;
            Assert.True(TreeOf(window, column).SelectedItem == row, $"The tree of {column.Title} selects another row, {when}");
            Assert.True(ValuesOf(column).Order().SequenceEqual(column.ValueRows.Select(static row => row.Name).Intersect(vm.SelectedValueNames).Order()),
                $"{column.Title} selects other values, {when}");
            Assert.EndsWith($": {(path is null ? 0 : file.File.Data.GetValueOrDefault(path)?.Count ?? 0)}", column.StatusText);
        }
    });

    /// <summary>Some of forty keys, on several levels, with some of up to five values each, one in six different.</summary>
    private string RandomFile(string name, int seed)
    {
        var random = new Random(seed);
        var text = new StringBuilder();
        for (var key = 0; key < 40; key++)
        {
            if (random.Next(8) == 0) continue;
            text.AppendLine($"[HKEY_CURRENT_USER\\T{key % 4}\\K{key:00}{(key % 5 == 0 ? "\\Sub\\Deep" : "")}]");
            for (var value = 0; value < key % 6; value++)
            {
                if (random.Next(10) > 0) text.AppendLine($"{(value == 0 ? "@" : $"\"v{value:00}\"")}=\"{(random.Next(6) == 0 ? "other" : "same")}\"");
            }
        }
        return Write(name, text.ToString());
    }
}
