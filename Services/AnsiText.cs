using System.Runtime.InteropServices;
using System.Text;

namespace RegCompare.Services;

/// <summary>
/// Text in the system's ANSI code page (Windows-1252 in Western Europe): that of <c>REGEDIT4</c> files, and of
/// their <c>hex(2)</c> and <c>hex(7)</c> data. Windows converts it: the tables that .NET has for these code
/// pages would add 0.8 MB to the exe.
/// </summary>
public static unsafe partial class AnsiText
{
    private const uint CP_ACP = 0;

    [LibraryImport("kernel32.dll")]
    private static partial int MultiByteToWideChar(uint codePage, uint flags, byte* bytes, int byteCount, char* chars, int charCount);

    [LibraryImport("kernel32.dll")]
    private static partial int WideCharToMultiByte(uint codePage, uint flags, char* chars, int charCount, byte* bytes, int byteCount, nint defaultChar, nint usedDefaultChar);

    public static string Decode(ReadOnlySpan<byte> bytes) =>
        string.Create(Convert(bytes, []), bytes, static (chars, source) => Convert(source, chars));

    /// <summary>
    /// Encode a text. False when it would not read back the same: the code page does not have the character
    /// <paramref name="missing"/>, which Windows writes as a look-alike or a question mark.
    /// </summary>
    public static bool TryEncode(string text, out byte[] bytes, out string missing)
    {
        bytes = new byte[Convert(text, [])];
        Convert(text, bytes);
        var back = Decode(bytes);
        missing = "";
        if (back == text) return true;
        var at = text.AsSpan().CommonPrefixLength(back);
        missing = Rune.TryGetRuneAt(text, at, out var rune) ? rune.ToString() : text[at].ToString();
        return false;
    }

    // Each gives the length of the result, and writes it only when there is room for it.
    private static int Convert(ReadOnlySpan<byte> bytes, Span<char> chars)
    {
        fixed (byte* from = bytes)
        fixed (char* to = chars) return MultiByteToWideChar(CP_ACP, 0, from, bytes.Length, to, chars.Length);
    }

    private static int Convert(ReadOnlySpan<char> chars, Span<byte> bytes)
    {
        fixed (char* from = chars)
        fixed (byte* to = bytes) return WideCharToMultiByte(CP_ACP, 0, from, chars.Length, to, bytes.Length, 0, 0);
    }
}
