using System.Globalization;
using System.Text;
using RegCompare.Models;

namespace RegCompare.Services;

/// <summary>
/// A value as the grids show it: its type, its name and its data, numbers with their decimal value and text
/// decoded from its hex bytes.
/// </summary>
public static class RegTypeFormatter
{
    /// <summary>The type of a value, from its data as the file writes it.</summary>
    public static RegValueType InferType(string raw)
    {
        var span = raw.AsSpan();
        if (span.Length >= 2 && span[0] == '"' && span[^1] == '"') return RegValueType.RegSz;
        // The type a hex(n) prefix names, however written (hex(4), hex(04)); any other type (REG_NONE,
        // REG_LINK, resource lists...) is shown as binary data.
        if (RegData.TryParseHexType(raw, out var type, out _))
        {
            return type switch
            {
                2 => RegValueType.RegExpandSz,
                7 => RegValueType.RegMultiSz,
                0xb => RegValueType.RegQword,
                4 => RegValueType.RegDword,
                _ => RegValueType.RegBinary,
            };
        }
        if (span.StartsWith("hex(", StringComparison.OrdinalIgnoreCase)) return RegValueType.RegBinary;
        if (span.StartsWith("dword:", StringComparison.OrdinalIgnoreCase)) return RegValueType.RegDword;
        if (span.StartsWith("qword:", StringComparison.OrdinalIgnoreCase)) return RegValueType.RegQword;
        return RegValueType.RegSz;
    }

    /// <summary>The name of a type in the grids: without <c>REG_</c>, for a narrow Type column.</summary>
    public static string GetTypeName(RegValueType type) => type switch
    {
        RegValueType.RegSz => "SZ",
        RegValueType.RegExpandSz => "EXPAND_SZ",
        RegValueType.RegMultiSz => "MULTI_SZ",
        RegValueType.RegDword => "DWORD",
        RegValueType.RegQword => "QWORD",
        RegValueType.RegBinary => "BINARY",
        _ => "SZ",
    };

    /// <summary>
    /// The data of a value, from what the file writes:
    /// <list type="bullet">
    /// <item>SZ: the text between the quotes, its .reg escapes (<c>\\</c>, <c>\"</c>) decoded.</item>
    /// <item>DWORD, QWORD: <c>0x0000000a (10)</c>.</item>
    /// <item>MULTI_SZ: its strings, one per line.</item>
    /// <item>EXPAND_SZ: its text, up to the first NUL.</item>
    /// <item>BINARY, and what cannot be read: as written.</item>
    /// </list>
    /// MULTI_SZ and EXPAND_SZ bytes are UTF-16LE in a version 5 file (an odd byte count is shown as
    /// raw text), ANSI in a <c>REGEDIT4</c> file (<paramref name="regedit4"/>).
    /// </summary>
    public static string GetDisplayValue(string raw, bool regedit4 = false, bool lfLines = false)
    {
        var span = raw.AsSpan();
        if (span.Length >= 2 && span[0] == '"' && span[^1] == '"')
        {
            // reg.exe writes each \n of the data as \r\n (a \r\n as \r\r\n): the data is shown, one break
            // per break of the data (see RegData.StringData).
            return RegData.StringData(UnescapeRegString(raw.AsSpan(1, raw.Length - 2)), lfLines);
        }
        if (span.StartsWith("dword:", StringComparison.OrdinalIgnoreCase))
        {
            var hex = span[6..].Trim();
            return uint.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number) ? $"0x{hex} ({number})" : $"0x{hex}";
        }
        if (span.StartsWith("qword:", StringComparison.OrdinalIgnoreCase))
        {
            var hex = span[6..].Trim();
            return ulong.TryParse(hex, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number) ? $"0x{hex} ({number})" : $"0x{hex}";
        }
        // Hex data read as RegData compares it (hex(04), a trailing comma), so that what shows the same
        // compares the same. Binary data shows as written: its bytes are not even read.
        if (RegData.TryParseHexType(raw, out var type, out _) && type is 2 or 4 or 7 or 0xb && RegData.TryParseHex(raw, out _, out var bytes))
        {
            return type switch
            {
                7 => DecodeMultiSz(bytes, regedit4),
                2 => DecodeExpandSz(bytes, regedit4),
                _ => DecodeLittleEndianNumber(bytes, type == 4 ? 4 : 8),
            } ?? raw;
        }
        return raw;
    }

    /// <summary>
    /// The name of a value as the grids show it, as Registry Editor does: <c>(Default)</c> for the default
    /// value, whose name is empty, the others without their .reg escapes (<c>C:\\Windows</c> reads
    /// <c>C:\Windows</c>).
    /// </summary>
    public static string GetDisplayName(string name) => name.Length == 0 ? "(Default)" : UnescapeRegString(name);

    private static string UnescapeRegString(ReadOnlySpan<char> inner)
    {
        if (inner.IndexOf('\\') < 0) return inner.ToString();

        var sb = new StringBuilder(inner.Length);
        for (var i = 0; i < inner.Length; i++)
        {
            var c = inner[i];
            if (c == '\\' && i + 1 < inner.Length)
            {
                var next = inner[i + 1];
                if (next == '\\' || next == '"')
                {
                    sb.Append(next);
                    i++;
                    continue;
                }
            }
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static string? DecodeMultiSz(byte[] bytes, bool ansi)
    {
        var text = DecodeText(bytes, ansi);
        if (text is null) return null;
        // Each string ends with a NUL, the list with one more: an empty string in the middle stays.
        return string.Join('\n', text.TrimEnd('\0').Split('\0'));
    }

    /// <summary>The text up to its first NUL, as Registry Editor shows it.</summary>
    private static string? DecodeExpandSz(byte[] bytes, bool ansi)
    {
        var text = DecodeText(bytes, ansi);
        if (text is null) return null;
        var nul = text.IndexOf('\0');
        return nul < 0 ? text : text[..nul];
    }

    /// <summary>
    /// The text held by bytes: ANSI, or UTF-16LE. Null for an odd number of bytes in UTF-16 (not text, then).
    /// </summary>
    private static string? DecodeText(byte[] bytes, bool ansi)
    {
        if (ansi) return AnsiText.Decode(bytes);
        if (bytes.Length % 2 != 0) return null;
        return Encoding.Unicode.GetString(bytes);
    }

    /// <summary>
    /// Decode a little-endian hex byte list (the <c>hex(b):</c> QWORD / <c>hex(4):</c> DWORD
    /// serializations) into the same <c>0xHHHH (decimal)</c> display used for dword/qword values.
    /// Returns null when the byte count does not match the expected width.
    /// </summary>
    private static string? DecodeLittleEndianNumber(byte[] bytes, int byteCount)
    {
        if (bytes.Length != byteCount) return null;
        var value = 0UL;
        for (var i = bytes.Length - 1; i >= 0; i--) value = (value << 8) | bytes[i];
        var hex = value.ToString(byteCount == 8 ? "x16" : "x8", CultureInfo.InvariantCulture);
        return $"0x{hex} ({value})";
    }
}
