using System.Text;
using RegCompare.Models;

namespace RegCompare.Services;

/// <summary>Reads .reg files as Registry Editor does. No file is refused: a line that cannot be read is skipped.</summary>
public static class RegFileParser
{
    internal const string Regedit4Header = "REGEDIT4";
    private const string Version5Header = "Windows Registry Editor";

    /// <summary>Longer texts seldom come back: it is not worth looking for them.</summary>
    private const int MaxShared = 40;

    /// <summary>
    /// Parse the .reg file at <paramref name="path"/>. Each value keeps its data as written (its raw
    /// text, the type prefix included):
    /// <list type="bullet">
    /// <item>a string goes on until its closing quote, lines below when its data holds line breaks,
    /// which are kept exactly as the file writes them; what follows the closing quote (a comment) is
    /// not data. A quote on a later line closes it only when it ends that line (a comment may follow):
    /// otherwise the string is broken (an unescaped <c>\</c> before its quote) and its line is dropped,
    /// as is a string never closed;</item>
    /// <item>other data (dword:, hex…) ends at a <c>;</c> comment; a line ending with a backslash goes
    /// on with the next lines of hex data (blank and comment lines between them are skipped), joined;</item>
    /// <item><c>[key]</c> takes the text up to the <c>]</c> that ends the line or that a <c>;</c> comment
    /// follows (a name may hold <c>]</c>; without such a one, up to the last), without trailing
    /// backslashes; a key whose name starts with a space (or "- ") is not a key, and the values below it
    /// are dropped, as Registry Editor does;</item>
    /// <item>only lines starting with <c>"</c> or <c>@</c> are values: anything else is skipped.</item>
    /// </list>
    /// A key or value met twice keeps the later data.
    /// </summary>
    public static RegFile Parse(string path)
    {
        var info = new FileInfo(path);
        using var file = new RegText(path);
        var text = file.Span;
        // With room for every key from the start: growing with them, the table of a large export would set off
        // several collections of the whole memory.
        var data = new Dictionary<string, Dictionary<string, string>>(text.Count("\n["), StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string>? currentKey = null;
        bool? isRegedit4 = null;
        int lfEnds = 0, crlfEnds = 0;

        // The same names and short data come back all the time: each is kept once.
        var known = new HashSet<string>(StringComparer.Ordinal);
        var alike = known.GetAlternateLookup<ReadOnlySpan<char>>();
        string Once(ReadOnlySpan<char> part)
        {
            if (part.Length > MaxShared) return part.ToString();
            if (!alike.TryGetValue(part, out var same)) known.Add(same = part.ToString());
            return same;
        }

        var pos = 0;
        while (NextLine(text, ref pos, out var lineStart, out var lineEnd))
        {
            // The line ending most lines use is the file's (a header added by a script may differ).
            CountEnding(text, lineEnd, 1, ref lfEnds, ref crlfEnds);
            var lead = lineStart;
            while (lead < lineEnd && IsBlank(text[lead])) lead++;
            var span = text[lead..lineEnd].TrimEnd();
            if (span.IsEmpty) continue;

            // The first line is the header: "REGEDIT4" or "Windows Registry Editor Version 5.00".
            isRegedit4 ??= span.Equals(Regedit4Header, StringComparison.OrdinalIgnoreCase);
            if (span[0] == ';') continue;

            if (span[0] == '[')
            {
                currentKey = OpenKey(span, data);
                continue;
            }

            if (currentKey is null) continue;
            if (span[0] != '"' && span[0] != '@') continue;

            // The name: quoted (it may hold '=' and escaped quotes), or "@" for the default value, whose
            // name in the registry is empty (a value literally named "(Default)" is another value).
            string name;
            int afterName;
            if (span[0] == '"')
            {
                var close = IndexOfClosingQuote(span, 1);
                if (close < 0) continue;
                name = Once(span[1..close]);
                afterName = close + 1;
            }
            else
            {
                name = "";
                afterName = 1;
            }

            var eq = afterName;
            while (eq < span.Length && IsBlank(span[eq])) eq++;
            if (eq >= span.Length || span[eq] != '=') continue;
            var valueStart = eq + 1;
            while (valueStart < span.Length && IsBlank(span[valueStart])) valueStart++;
            if (valueStart >= span.Length) continue;

            if (span[valueStart] == '"')
            {
                // A string, up to its closing quote: on this line, or lines below when its data holds
                // line breaks (Registry Editor writes them as they are). Kept exactly as written.
                var start = lead + valueStart;
                var close = IndexOfClosingQuote(text, start + 1);
                // Never closed, or closed by a quote that does not end its line (the next value's): a
                // broken string, whose line alone is dropped.
                if (close < 0 || (close >= lineEnd && !EndsItsLine(text, close + 1))) continue;
                currentKey[name] = Once(text[start..(close + 1)]);
                // A string that went on below: the lines it took are done. The end of its first line
                // was data; its line ends after the closing quote.
                if (close >= lineEnd)
                {
                    CountEnding(text, lineEnd, -1, ref lfEnds, ref crlfEnds);
                    var after = text[close..].IndexOfAny('\r', '\n');
                    if (after >= 0) CountEnding(text, close + after, 1, ref lfEnds, ref crlfEnds);
                    pos = EndOfLineAfter(text, close);
                }
                continue;
            }

            var value = CutComment(span[valueStart..]).TrimEnd();
            if (value.Length > 0 && value[^1] == '\\')
            {
                currentKey[name] = ReadContinuation(text, ref pos, value[..^1].TrimEnd());
                continue;
            }
            currentKey[name] = Once(value);
        }

        return new RegFile
        {
            Path = path,
            FileName = System.IO.Path.GetFileName(path),
            Modified = info.LastWriteTime,
            SizeBytes = info.Length,
            Data = data,
            IsRegedit4 = isRegedit4 == true,
            LfLines = lfEnds > crlfEnds,
        };
    }

    /// <summary>
    /// The key a <c>[…]</c> line opens (created on first sight), or null when the line names no key:
    /// no closing bracket, a name starting with a space or with "- " (Registry Editor ignores those
    /// lines and the values below them).
    /// </summary>
    private static Dictionary<string, string>? OpenKey(ReadOnlySpan<char> line, Dictionary<string, Dictionary<string, string>> data)
    {
        var close = KeyEnd(line);
        if (close < 1) return null;
        var name = line[1..close];
        if (name.IsEmpty || IsBlank(name[0])) return null;
        if (name[0] == '-' && (name.Length == 1 || IsBlank(name[1]))) return null;
        // "[HKEY_CURRENT_USER\Software\]" is "[HKEY_CURRENT_USER\Software]".
        name = name.TrimEnd('\\');
        if (name.IsEmpty || name.SequenceEqual("-")) return null;

        var keyPath = name.ToString();
        if (!data.TryGetValue(keyPath, out var key))
        {
            key = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            data[keyPath] = key;
        }
        return key;
    }

    /// <summary>
    /// The <c>]</c> closing a key line: the first one that ends the line or that a <c>;</c> comment
    /// follows (a name may hold <c>]</c> itself: <c>[HKEY_CURRENT_USER\Software\[x]]</c>); the last one
    /// when none does.
    /// </summary>
    private static int KeyEnd(ReadOnlySpan<char> line)
    {
        var i = line.IndexOf(']');
        while (i >= 0)
        {
            var rest = line[(i + 1)..].TrimStart(" \t");
            if (rest.IsEmpty || rest[0] == ';') return i;
            var next = line[(i + 1)..].IndexOf(']');
            if (next < 0) break;
            i += next + 1;
        }
        return line.LastIndexOf(']');
    }

    /// <summary>Count (or, with a <paramref name="delta"/> of -1, take back) the line ending at <paramref name="end"/>.</summary>
    private static void CountEnding(ReadOnlySpan<char> text, int end, int delta, ref int lf, ref int crlf)
    {
        if (end >= text.Length) return;
        if (text[end] == '\n') lf += delta;
        else if (end + 1 < text.Length && text[end + 1] == '\n') crlf += delta;
    }

    /// <summary>True when only blanks, or a <c>;</c> comment, follow <paramref name="index"/> on its line.</summary>
    private static bool EndsItsLine(ReadOnlySpan<char> text, int index)
    {
        while (index < text.Length && IsBlank(text[index])) index++;
        return index >= text.Length || text[index] is '\r' or '\n' or ';';
    }

    /// <summary>
    /// The rest of a value continued with a backslash: the next lines of hex data, joined (a line
    /// ending with a backslash goes on again). Blank and comment lines between them are skipped; a line
    /// that is not hex data ends the value and is read again as a line of its own.
    /// </summary>
    private static string ReadContinuation(ReadOnlySpan<char> text, ref int pos, ReadOnlySpan<char> head)
    {
        var value = new StringBuilder();
        value.Append(head);
        while (true)
        {
            var before = pos;
            if (!NextLine(text, ref pos, out var lineStart, out var lineEnd)) break;
            var line = text[lineStart..lineEnd].Trim();
            if (line.IsEmpty || line[0] == ';') continue;

            var piece = CutComment(line).TrimEnd();
            if (!IsHexData(piece))
            {
                pos = before;
                break;
            }
            var goesOn = piece.Length > 0 && piece[^1] == '\\';
            if (goesOn) piece = piece[..^1].TrimEnd();
            value.Append(piece);
            if (!goesOn) break;
        }
        return value.ToString();
    }

    /// <summary>Hex digits, commas and blanks (and the continuation backslash): a line of hex data.</summary>
    private static bool IsHexData(ReadOnlySpan<char> line)
    {
        if (line.IsEmpty) return false;
        foreach (var c in line)
        {
            if (!(char.IsAsciiHexDigit(c) || c is ',' or ' ' or '\t' or '\\')) return false;
        }
        return true;
    }

    /// <summary>The data before a <c>;</c> comment (dword and hex data never hold one).</summary>
    private static ReadOnlySpan<char> CutComment(ReadOnlySpan<char> data)
    {
        var semicolon = data.IndexOf(';');
        return semicolon < 0 ? data : data[..semicolon];
    }

    private static bool IsBlank(char c) => c is ' ' or '\t';

    /// <summary>
    /// The next line of <paramref name="text"/> from <paramref name="pos"/>: its bounds (without its
    /// end, which is \r\n, \n or \r), and <paramref name="pos"/> moved past it. False at the end.
    /// </summary>
    private static bool NextLine(ReadOnlySpan<char> text, ref int pos, out int start, out int end)
    {
        start = pos;
        end = pos;
        if (pos >= text.Length) return false;
        var next = text[pos..].IndexOfAny('\r', '\n');
        if (next < 0)
        {
            end = text.Length;
            pos = text.Length;
            return true;
        }
        end = pos + next;
        pos = end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1);
        return true;
    }

    /// <summary>The position after the end of the line holding <paramref name="index"/>.</summary>
    private static int EndOfLineAfter(ReadOnlySpan<char> text, int index)
    {
        var next = text[index..].IndexOfAny('\r', '\n');
        if (next < 0) return text.Length;
        var end = index + next;
        return end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1);
    }

    /// <summary>
    /// True when the file's first line is a .reg header (<c>Windows Registry Editor …</c> or
    /// <c>REGEDIT4</c>), in any encoding the parser reads. Used for files without extension.
    /// </summary>
    public static bool HasRegHeader(string path)
    {
        var start = new byte[4096];
        using var stream = File.OpenRead(path);
        var read = stream.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);

        var text = RegText.Decode(start[..read], partial: true).AsSpan().TrimStart();
        return text.StartsWith(Version5Header, StringComparison.OrdinalIgnoreCase)
            || text.StartsWith(Regedit4Header, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Index of the quote that closes a quoted text, searched from <paramref name="start"/> and
    /// honoring backslash escapes (<c>\"</c> and <c>\\</c>). Returns -1 when there is none.
    /// </summary>
    private static int IndexOfClosingQuote(ReadOnlySpan<char> text, int start)
    {
        for (var i = start; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '\\') { i++; continue; }
            if (c == '"') return i;
        }
        return -1;
    }
}
