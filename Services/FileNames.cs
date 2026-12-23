namespace RegCompare.Services;

/// <summary>The names files are shown by in titles and lists.</summary>
public static class FileNames
{
    /// <summary>
    /// Each file's name; for files that share it, followed by as much of their folder as tells them
    /// apart: <c>a.reg (x)</c> and <c>a.reg (y)</c>, <c>a.reg (C:\x)</c> and <c>a.reg (D:\x)</c>,
    /// <c>a.reg (C:\)</c> for a drive root.
    /// </summary>
    public static List<string> Distinct(IReadOnlyList<string> paths)
    {
        var names = paths.Select(static p => Path.GetFileName(p)).ToList();
        var shared = Enumerable.Range(0, paths.Count)
            .GroupBy(i => names[i], StringComparer.OrdinalIgnoreCase)
            .Where(static g => g.Count() > 1);
        foreach (var group in shared)
        {
            var members = group.ToList();
            for (var depth = 1; ; depth++)
            {
                var tails = members.Select(i => FolderTail(paths[i], depth)).ToList();
                var apart = tails.Select(static tail => tail.Text).Distinct(StringComparer.OrdinalIgnoreCase).Count() == tails.Count;
                if (!apart && !tails.All(static tail => tail.IsWhole)) continue;
                for (var k = 0; k < members.Count; k++) names[members[k]] += $" ({tails[k].Text})";
                break;
            }
        }
        return names;
    }

    /// <summary>The last <paramref name="depth"/> folders of the path, or its whole folder (its root included) when it has no more.</summary>
    private static (string Text, bool IsWhole) FolderTail(string path, int depth)
    {
        var folder = Path.GetDirectoryName(path) ?? "";
        var segments = folder.TrimEnd('\\').Split('\\');
        return depth >= segments.Length ? (folder, true) : (string.Join('\\', segments[^depth..]), false);
    }
}
