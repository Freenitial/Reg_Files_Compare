using System.Text;
using RegCompare.Models;
using RegCompare.Services;
using Xunit;

namespace RegCompare.Tests;

public class DiffEngineTests
{
    private static RegFile MakeFile(string name, Dictionary<string, Dictionary<string, string>> data) => new()
    {
        Path = $@"C:\fake\{name}",
        FileName = name,
        Modified = System.DateTime.UtcNow,
        SizeBytes = 100,
        Data = data,
    };

    private static DiffStatus KeyStatus(DiffEngine diff, string path, int file) =>
        diff.Find(path) is { } key ? diff.StatusOf(key, file) : DiffStatus.Hidden;

    [Fact]
    public void KeyStatus_OfTheReference()
    {
        var refFile = MakeFile("ref.reg", new() { ["A"] = new() { ["v"] = "\"x\"" } });
        var diff = new DiffEngine([refFile]);
        Assert.Equal(DiffStatus.Reference, KeyStatus(diff, "A", 0));
        Assert.Equal(DiffStatus.Hidden, KeyStatus(diff, "Missing", 0));
    }

    [Fact]
    public void KeyStatus_OfAnotherFile()
    {
        var refFile = MakeFile("ref.reg", new() { ["KeyA"] = new(), ["KeyB"] = new() });
        var other = MakeFile("other.reg", new() { ["KeyA"] = new(), ["KeyC"] = new() });

        var diff = new DiffEngine([refFile, other]);
        Assert.Equal(DiffStatus.Exists, KeyStatus(diff, "KeyA", 1));
        Assert.Equal(DiffStatus.Missing, KeyStatus(diff, "KeyB", 1));
        Assert.Equal(DiffStatus.Added, KeyStatus(diff, "KeyC", 1));
    }

    [Fact]
    public void ValueStatus_OfAnotherFile()
    {
        var refFile = MakeFile("ref.reg", new()
        {
            ["K"] = new() { ["same"] = "\"same\"", ["differ"] = "\"a\"", ["onlyref"] = "\"r\"" }
        });
        var other = MakeFile("other.reg", new()
        {
            ["K"] = new() { ["same"] = "\"same\"", ["differ"] = "\"b\"", ["onlyother"] = "\"o\"" }
        });
        var diff = new DiffEngine([refFile, other]);

        Assert.Equal(DiffStatus.Identical, diff.StatusOf(diff.Find("K")!, "same", 1));
        Assert.Equal(DiffStatus.Different, diff.StatusOf(diff.Find("K")!, "differ", 1));
        Assert.Equal(DiffStatus.Missing, diff.StatusOf(diff.Find("K")!, "onlyref", 1));
        Assert.Equal(DiffStatus.Added, diff.StatusOf(diff.Find("K")!, "onlyother", 1));
    }

    // Keys in tree order: a key whose parent has no header of its own stays under that parent, before
    // the parent's next sibling ("A\X" before "AB", where '\' sorts after the letters).
    [Fact]
    public void TreeOrder_GoesLevelByLevel()
    {
        var file = MakeFile("f.reg", new() { ["AB"] = new(), ["A\\X"] = new(), ["a\\x\\Y"] = new(), ["A B"] = new(), ["B"] = new() });
        var diff = new DiffEngine([file]);
        Assert.Equal(["A\\X", "a\\x\\Y", "A B", "AB", "B"], diff.Keys.Select(static key => key.Path));
        Assert.Equal(0, KeyPathComparer.Instance.Compare("HKCU\\Software", "hkcu\\SOFTWARE"));
    }

    // Two names are the same key in that order when they are in the dictionary of a file, for every letter that
    // has a case ("ſ" is not an "S" there; "𐐨" is a "𐐀").
    [Fact]
    public void TreeOrder_HasTheCaseRuleOfTheFiles()
    {
        var letters = Enumerable.Range(0, 0x110000).Where(Rune.IsValid).Select(static code => new Rune(code));
        var otherwise =
            from letter in letters
            from other in new[] { Rune.ToUpperInvariant(letter), Rune.ToLowerInvariant(letter) }
            where other != letter
            let same = StringComparer.OrdinalIgnoreCase.Equals($"K\\{letter}", $"K\\{other}")
            where same != (KeyPathComparer.Instance.Compare($"K\\{letter}", $"K\\{other}") == 0)
            select $"{letter} (U+{letter.Value:X4}) and {other}";
        Assert.Empty(otherwise);
    }

    // The reference column's bold: a key whose value differs in one other file, and its ancestors.
    [Fact]
    public void TheReference_ShowsAChangeOfAnyFile_AndTheWayToIt()
    {
        var refFile = MakeFile("ref.reg", new() { ["Root"] = new(), ["Root\\K"] = new() { ["v"] = "\"a\"" }, ["Root\\Same"] = new() });
        var b = MakeFile("b.reg", new() { ["Root"] = new(), ["Root\\K"] = new() { ["v"] = "\"a\"" }, ["Root\\Same"] = new() });
        var c = MakeFile("c.reg", new() { ["Root"] = new(), ["Root\\K"] = new() { ["v"] = "\"DIFFERENT\"" }, ["Root\\Same"] = new() });

        var diff = new DiffEngine([refFile, b, c]);
        Assert.True(diff.IsBranchChanged(diff.Find("Root\\K")!, 0));
        Assert.True(diff.IsBranchChanged(diff.Find("Root")!, 0));
        Assert.False(diff.IsBranchChanged(diff.Find("Root\\Same")!, 0));
    }

    [Fact]
    public void TheReference_ShowsNothing_WhenTheFilesAreTheSame()
    {
        var refFile = MakeFile("ref.reg", new() { ["K"] = new() { ["v"] = "\"a\"" } });
        var b = MakeFile("b.reg", new() { ["K"] = new() { ["v"] = "\"a\"" } });

        var diff = new DiffEngine([refFile, b]);
        Assert.False(diff.IsBranchChanged(diff.Find("K")!, 0));
    }

    // A key missing from another file counts as a change for the reference.
    [Fact]
    public void TheReference_ShowsAKeyMissingElsewhere()
    {
        var refFile = MakeFile("ref.reg", new() { ["K"] = new() });
        var b = MakeFile("b.reg", new() { ["Other"] = new() });

        var diff = new DiffEngine([refFile, b]);
        Assert.True(diff.IsBranchChanged(diff.Find("K")!, 0));
    }

    // The reference column's bold for a value: added, missing or different in at least one other file.
    [Fact]
    public void TheReference_ShowsAValueChangedInAnyFile()
    {
        var refFile = MakeFile("ref.reg", new() { ["K"] = new() { ["same"] = "\"x\"", ["differ"] = "\"a\"", ["gone"] = "\"g\"" } });
        var b = MakeFile("b.reg", new() { ["K"] = new() { ["same"] = "\"x\"", ["differ"] = "\"a\"", ["gone"] = "\"g\"" } });
        var c = MakeFile("c.reg", new() { ["K"] = new() { ["same"] = "\"x\"", ["differ"] = "\"b\"", ["new"] = "\"n\"" } });

        var diff = new DiffEngine([refFile, b, c]);
        Assert.False(diff.IsChanged(diff.Find("K")!, "same", 0));
        Assert.True(diff.IsChanged(diff.Find("K")!, "differ", 0));
        Assert.True(diff.IsChanged(diff.Find("K")!, "gone", 0));
        Assert.True(diff.IsChanged(diff.Find("K")!, "new", 0));
    }

    // Names are compared without regard to case, as the registry does; data is compared exactly.
    [Fact]
    public void ValueStatus_NamesIgnoreCase_DataDoesNot()
    {
        // Dictionaries as the parser builds them.
        static Dictionary<string, Dictionary<string, string>> Data(string key, string name, string raw) =>
            new(System.StringComparer.OrdinalIgnoreCase) { [key] = new(System.StringComparer.OrdinalIgnoreCase) { [name] = raw } };
        var refFile = MakeFile("ref.reg", Data("K", "Name", "\"Data\""));
        var other = MakeFile("other.reg", Data("k", "NAME", "\"data\""));

        var diff = new DiffEngine([refFile, other]);
        Assert.Equal(DiffStatus.Exists, KeyStatus(diff, "K", 1));
        Assert.Equal(DiffStatus.Different, diff.StatusOf(diff.Find("K")!, "name", 1));
    }

    [Fact]
    public void AChangedValue_IsSeenFromTheKeyAbove()
    {
        var refFile = MakeFile("ref.reg", new()
        {
            ["Root"] = new(),
            ["Root\\Sub"] = new() { ["v"] = "\"a\"" },
        });
        var other = MakeFile("other.reg", new()
        {
            ["Root"] = new(),
            ["Root\\Sub"] = new() { ["v"] = "\"DIFF\"" },
        });
        var diff = new DiffEngine([refFile, other]);

        Assert.True(diff.IsBranchChanged(diff.Find("Root")!, 1));
    }

    // Dictionaries as the parser builds them: names without regard to case.
    private static RegFile Parsed(string name, params (string Key, (string Name, string Raw)[] Values)[] keys)
    {
        var data = new Dictionary<string, Dictionary<string, string>>(System.StringComparer.OrdinalIgnoreCase);
        foreach (var (key, values) in keys)
        {
            var map = data[key] = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (var (value, raw) in values) map[value] = raw;
        }
        return MakeFile(name, data);
    }

    // The keys of every file, in tree order whatever the order each file lists them in, spelled as in the
    // first file that has them.
    [Fact]
    public void Keys_OfEveryFile_AreInTreeOrder_InTheFirstSpelling()
    {
        var diff = new DiffEngine(
        [
            Parsed("ref", (@"HKLM\B", []), (@"HKLM\A\Sub", []), (@"HKLM\A", [])),
            Parsed("b", (@"hklm\a", []), (@"HKLM\AB", []), (@"HKLM\A\Z", []), (@"HKLM", [])),
            Parsed("c", (@"HKLM\ab\x", [])),
        ]);
        Assert.Equal([@"HKLM", @"HKLM\A", @"HKLM\A\Sub", @"HKLM\A\Z", @"HKLM\AB", @"HKLM\ab\x", @"HKLM\B"], diff.Keys.Select(static key => key.Path));
        Assert.Same(diff.Keys[1], diff.Find(@"hkLM\a"));
        Assert.Null(diff.Find(@"HKLM\C"));
    }

    // A change is told of its key alone, and of every branch above it; not of its neighbors, even one whose
    // name starts the same.
    [Fact]
    public void AChange_IsSeenInItsKey_AndInTheBranchesAbove()
    {
        var diff = new DiffEngine(
        [
            Parsed("ref", (@"R", []), (@"R\A", [("v", "dword:1")]), (@"R\A\Deep\Er", [("v", "dword:1")]), (@"R\AB", [("v", "dword:1")])),
            Parsed("b", (@"R", []), (@"R\A", [("v", "dword:00000001")]), (@"R\A\Deep\Er", [("v", "dword:2")]), (@"R\AB", [("v", "dword:1")])),
            Parsed("c", (@"R", []), (@"R\A", [("v", "dword:1")]), (@"R\A\Deep\Er", [("v", "dword:1")])),
        ]);
        (bool Own, bool Branch) Seen(string path, int file) => (diff.IsChanged(diff.Find(path)!, file), diff.IsBranchChanged(diff.Find(path)!, file));

        Assert.Equal((false, true), Seen(@"R", 1));
        Assert.Equal((false, true), Seen(@"R\A", 1));
        Assert.Equal((true, true), Seen(@"R\A\Deep\Er", 1));
        Assert.Equal((false, false), Seen(@"R\AB", 1));

        Assert.Equal((false, true), Seen(@"R", 2));
        Assert.Equal((false, false), Seen(@"R\A", 2));
        Assert.Equal((true, true), Seen(@"R\AB", 2));

        // The reference: what changed in any file.
        Assert.Equal((false, true), Seen(@"R\A", 0));
        Assert.Equal((true, true), Seen(@"R\AB", 0));
    }

    // The values of a key in any file, the default one first, spelled as in the first file that has them.
    [Fact]
    public void ValueNames_AreThoseOfEveryFile_InAlphabeticalOrder()
    {
        var diff = new DiffEngine(
        [
            Parsed("ref", ("K", [("b", "\"1\""), ("A", "\"1\"")])),
            Parsed("b", ("K", [("a", "\"1\""), ("", "\"1\""), ("C", "\"1\"")])),
            Parsed("c", ("Other", [])),
        ]);
        Assert.Equal(["", "A", "b", "C"], diff.ValueNames(diff.Find("K")!));
    }

    // Whatever the order in which files list their keys and values, the comparison is the one its definition
    // gives: looked for key by key, in every file.
    [Fact]
    public void AnyFiles_CompareAsDefined()
    {
        var random = new Random(3);
        for (var round = 0; round < 200; round++)
        {
            var files = Enumerable.Range(0, random.Next(1, 5)).Select(i => Parsed($"{i}", Enumerable.Range(0, random.Next(12)).Select(_ =>
                (string.Join('\\', Enumerable.Range(0, random.Next(1, 4)).Select(_ => "aAbB c"[random.Next(6)].ToString() + "xy"[random.Next(2)])),
                Enumerable.Range(0, random.Next(4)).Select(_ => ("vVwW"[random.Next(4)].ToString(), $"dword:{random.Next(2)}")).ToArray())).ToArray())).ToArray();
            var diff = new DiffEngine(files);

            var paths = files.SelectMany(static file => file.Data.Keys).Distinct(StringComparer.OrdinalIgnoreCase).Order(KeyPathComparer.Instance).ToList();
            Assert.Equal(paths, diff.Keys.Select(static key => key.Path));
            for (var file = 0; file < files.Length; file++)
            {
                Assert.All(diff.Keys, key =>
                {
                    Assert.Same(key, diff.Find(key.Path.ToUpperInvariant()));
                    Assert.Same(files[file].Data.GetValueOrDefault(key.Path), key[file]);
                    Assert.Equal(Changed(key.Path), diff.IsChanged(key, file));
                    Assert.Equal(paths.Any(path => (path == key.Path || DiffEngine.IsBelow(path, key.Path)) && Changed(path)), diff.IsBranchChanged(key, file));
                });

                bool Changed(string path) => file == 0
                    ? Enumerable.Range(1, files.Length - 1).Any(other => Differ(files[other], files[0], path))
                    : Differ(files[file], files[0], path);
            }
        }

        static bool Differ(RegFile a, RegFile b, string path)
        {
            var (x, y) = (a.Data.GetValueOrDefault(path), b.Data.GetValueOrDefault(path));
            if (x is null || y is null) return x != y;
            return x.Count != y.Count || x.Any(value => y.GetValueOrDefault(value.Key) != value.Value);
        }
    }
}
