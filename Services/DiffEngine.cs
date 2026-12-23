using RegCompare.Models;

namespace RegCompare.Services;

/// <summary>A key that at least one of the compared files has.</summary>
public sealed class KeyDiff
{
    private readonly Dictionary<string, string>?[] _values;

    internal KeyDiff(string path, int files)
    {
        Path = path;
        _values = new Dictionary<string, string>?[files];
    }

    /// <summary>The path, spelled as in the first file that has it.</summary>
    public string Path { get; }

    /// <summary>Its place in <see cref="DiffEngine.Keys"/>.</summary>
    internal int Index { get; set; }

    /// <summary>The values a file has under this key, by name; null when the file does not have the key.</summary>
    public Dictionary<string, string>? this[int file]
    {
        get => _values[file];
        internal set => _values[file] = value;
    }
}

/// <summary>
/// The comparison of several files with the first one, the reference. Built once, off the UI thread;
/// nothing changes it afterwards.
/// </summary>
public sealed class DiffEngine
{
    private readonly KeyDiff[] _keys;
    private readonly int[] _end;

    /// <summary>
    /// For each file, how many keys changed before each index (one more than the keys): whether anything
    /// changed in a branch is then a subtraction. For the reference, the keys that changed in any file.
    /// </summary>
    private readonly int[][] _changesBefore;

    /// <param name="files">The files to compare, the reference first.</param>
    public DiffEngine(IReadOnlyList<RegFile> files)
    {
        Files = files;
        _keys = MergeKeys();
        _end = FindEnds();
        _changesBefore = FindChanges();
    }

    /// <summary>The compared files; the first one is the reference.</summary>
    public IReadOnlyList<RegFile> Files { get; }

    /// <summary>Every key that a file has, in tree order (<see cref="KeyPathComparer"/>).</summary>
    public IReadOnlyList<KeyDiff> Keys => _keys;

    /// <summary>The key at that path, or null when no file has it.</summary>
    public KeyDiff? Find(string path)
    {
        int first = 0, last = _keys.Length - 1;
        while (first <= last)
        {
            var middle = (first + last) / 2;
            var order = Compare(path, _keys[middle].Path);
            if (order == 0) return _keys[middle];
            if (order < 0) last = middle - 1;
            else first = middle + 1;
        }
        return null;
    }

    /// <summary>
    /// How a key of a file stands against the reference: <see cref="DiffStatus.Added"/>,
    /// <see cref="DiffStatus.Missing"/>, <see cref="DiffStatus.Exists"/> (in both), or
    /// <see cref="DiffStatus.Hidden"/> (in neither). A key of the reference is <see cref="DiffStatus.Reference"/>.
    /// </summary>
    public DiffStatus StatusOf(KeyDiff key, int file) =>
        StatusOf(file, key[file] is not null, key[0] is not null) ?? DiffStatus.Exists;

    /// <summary>The same for one value; in both files, it is <see cref="DiffStatus.Identical"/> or <see cref="DiffStatus.Different"/>.</summary>
    public DiffStatus StatusOf(KeyDiff key, string value, int file)
    {
        var here = key[file]?.GetValueOrDefault(value);
        var there = key[0]?.GetValueOrDefault(value);
        return StatusOf(file, here is not null, there is not null)
            ?? (Same(here!, file, there!) ? DiffStatus.Identical : DiffStatus.Different);
    }

    private static DiffStatus? StatusOf(int file, bool here, bool there) => (file, here, there) switch
    {
        (0, true, _) => DiffStatus.Reference,
        (_, false, false) => DiffStatus.Hidden,
        (_, true, false) => DiffStatus.Added,
        (_, false, true) => DiffStatus.Missing,
        _ => null,
    };

    /// <summary>
    /// Whether a key, or one of its own values, is added, missing or different in a file; for the
    /// reference, in any other file.
    /// </summary>
    public bool IsChanged(KeyDiff key, int file) => AnyChange(file, key.Index, key.Index + 1);

    /// <summary>The same for the key and all its subkeys.</summary>
    public bool IsBranchChanged(KeyDiff key, int file) => AnyChange(file, key.Index, _end[key.Index]);

    private bool AnyChange(int file, int from, int to) => _changesBefore[file][to] > _changesBefore[file][from];

    /// <summary>Whether a value is added, missing or different in a file; for the reference, in any other file.</summary>
    public bool IsChanged(KeyDiff key, string value, int file) =>
        file == 0
            ? Enumerable.Range(1, Files.Count - 1).Any(other => IsChanged(key, value, other))
            : StatusOf(key, value, file) is DiffStatus.Added or DiffStatus.Missing or DiffStatus.Different;

    /// <summary>The same, but not for the only reason that one of the two files lacks the whole key.</summary>
    public bool DiffersInKey(KeyDiff key, string value, int file) =>
        file == 0
            ? Enumerable.Range(1, Files.Count - 1).Any(other => DiffersInKey(key, value, other))
            : key[0] is not null && key[file] is not null && IsChanged(key, value, file);

    /// <summary>How many keys changed in one file or more.</summary>
    public int ChangedKeys => _changesBefore[0][^1];

    /// <summary>
    /// The names of the values a file has under a key, all files together, in alphabetical order (the
    /// default value, whose name is empty, first). Each is spelled as in the first file that has it.
    /// </summary>
    public List<string> ValueNames(KeyDiff key) =>
        Enumerable.Range(0, Files.Count)
            .SelectMany(file => key[file]?.Keys ?? Enumerable.Empty<string>())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

    private bool Same(string here, int file, string there) =>
        RegData.Same(here, Files[file].IsRegedit4, there, Files[0].IsRegedit4, Files[file].LfLines, Files[0].LfLines);

    /// <summary>The keys of every file, in tree order: those of each file are merged with the ones before.</summary>
    private KeyDiff[] MergeKeys()
    {
        var keys = new List<KeyDiff>();
        for (var file = 0; file < Files.Count; file++)
        {
            var own = InTreeOrder(Files[file].Data);
            var merged = new List<KeyDiff>(Math.Max(keys.Count, own.Length));
            var next = 0;
            foreach (var (path, values) in own)
            {
                var order = 1;
                while (next < keys.Count && (order = Compare(keys[next].Path, path)) < 0) merged.Add(keys[next++]);
                var key = next < keys.Count && order == 0 ? keys[next++] : new KeyDiff(path, Files.Count);
                key[file] = values;
                merged.Add(key);
            }
            while (next < keys.Count) merged.Add(keys[next++]);
            keys = merged;
        }

        for (var i = 0; i < keys.Count; i++) keys[i].Index = i;
        return [.. keys];
    }

    private static int Compare(string a, string b) => KeyPathComparer.Instance.Compare(a, b);

    /// <summary>
    /// The keys of a file in tree order. An export lists them so, except that Windows gives the volatile
    /// subkeys of a key after its other ones: that leaves a few runs in order, which are merged two by two until
    /// there is one. Sorting the whole would take ten times as long.
    /// </summary>
    private static KeyValuePair<string, Dictionary<string, string>>[] InTreeOrder(Dictionary<string, Dictionary<string, string>> data)
    {
        var keys = data.ToArray();
        var runs = new List<int> { 0 };
        for (var i = 1; i < keys.Length; i++)
        {
            if (Compare(keys[i - 1].Key, keys[i].Key) > 0) runs.Add(i);
        }

        var merged = runs.Count > 1 ? new KeyValuePair<string, Dictionary<string, string>>[keys.Length] : keys;
        while (runs.Count > 1)
        {
            var longer = new List<int>();
            for (var run = 0; run < runs.Count; run += 2)
            {
                var a = runs[run];
                var endOfA = run + 1 < runs.Count ? runs[run + 1] : keys.Length;
                var b = endOfA;
                var endOfB = run + 2 < runs.Count ? runs[run + 2] : keys.Length;
                longer.Add(a);
                for (var at = a; at < endOfB; at++)
                    merged[at] = b == endOfB || (a < endOfA && Compare(keys[a].Key, keys[b].Key) <= 0) ? keys[a++] : keys[b++];
            }
            (keys, merged, runs) = (merged, keys, longer);
        }
        return keys;
    }

    /// <summary>For each key, the index after its last subkey: in tree order, they follow it.</summary>
    private int[] FindEnds()
    {
        var end = new int[_keys.Length];
        var open = new Stack<int>();
        for (var i = 0; i <= _keys.Length; i++)
        {
            while (open.TryPeek(out var above) && (i == _keys.Length || !IsBelow(_keys[i].Path, _keys[above].Path)))
                end[open.Pop()] = i;
            open.Push(i);
        }
        return end;
    }

    /// <summary>Whether <paramref name="path"/> is a subkey of <paramref name="above"/>, at any depth.</summary>
    public static bool IsBelow(string path, string above) =>
        path.Length > above.Length && path[above.Length] == '\\' && path.StartsWith(above, StringComparison.OrdinalIgnoreCase);

    private int[][] FindChanges()
    {
        var changes = new int[Files.Count][];
        for (var file = 0; file < changes.Length; file++) changes[file] = new int[_keys.Length + 1];
        for (var i = 0; i < _keys.Length; i++)
        {
            var anywhere = false;
            for (var file = 1; file < changes.Length; file++)
            {
                var changed = Differs(_keys[i][file], file, _keys[i][0]);
                anywhere |= changed;
                changes[file][i + 1] = changes[file][i] + (changed ? 1 : 0);
            }
            changes[0][i + 1] = changes[0][i] + (anywhere ? 1 : 0);
        }
        return changes;
    }

    /// <summary>Whether a file and the reference differ on a key: only one has it, or their values differ.</summary>
    private bool Differs(Dictionary<string, string>? here, int file, Dictionary<string, string>? there)
    {
        if (here is null || there is null) return here != there;
        if (here.Count != there.Count) return true;
        // Two exports list the values of a key in the same order, most of the time: a name is looked up only
        // when they do not.
        var others = there.GetEnumerator();
        foreach (var (name, data) in here)
        {
            others.MoveNext();
            var (otherName, other) = others.Current;
            if (name != otherName && !there.TryGetValue(name, out other)) return true;
            if (!Same(data, file, other)) return true;
        }
        return false;
    }
}
