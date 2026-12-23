using System.Runtime.InteropServices;
using System.Text;

namespace RegCompare.Services;

/// <summary>
/// The text of a .reg file, whatever its encoding, for as long as it is read. UTF-16, which Registry Editor
/// writes, is read as it is into memory of its own, freed at once: exports take hundreds of MB, which the
/// garbage collector would stop on and keep for long.
/// </summary>
internal sealed unsafe class RegText : IDisposable
{
    /// <summary>How much is read at a time: Windows reads less than 4 GB at once, a span holds less than 2.</summary>
    private const int BlockSize = 1 << 26;

    /// <summary>The text: in memory of its own, or else decoded.</summary>
    private readonly char* _memory;
    private readonly int _length;
    private readonly string? _decoded;

    public RegText(string path)
    {
        using (var file = File.OpenHandle(path, options: FileOptions.SequentialScan))
        {
            Span<byte> mark = stackalloc byte[2];
            if (RandomAccess.Read(file, mark, 0) == 2 && mark is [0xFF, 0xFE])
            {
                var size = RandomAccess.GetLength(file) - mark.Length;
                if (size / sizeof(char) > int.MaxValue) throw new IOException("The file is larger than 4 GB.");
                _memory = (char*)NativeMemory.Alloc((nuint)size);
                try
                {
                    var read = 0L;
                    while (read < size)
                    {
                        var block = new Span<byte>((byte*)_memory + read, (int)Math.Min(size - read, BlockSize));
                        var count = RandomAccess.Read(file, block, mark.Length + read);
                        if (count == 0) break;
                        read += count;
                    }
                    _length = (int)(read / sizeof(char));
                }
                catch
                {
                    NativeMemory.Free(_memory);
                    throw;
                }
                return;
            }
        }
        _decoded = Decode(File.ReadAllBytes(path));
    }

    /// <summary>The text, until it is disposed of.</summary>
    public ReadOnlySpan<char> Span => _decoded ?? new ReadOnlySpan<char>(_memory, _length);

    public void Dispose() => NativeMemory.Free(_memory);

    /// <summary>
    /// Decode the bytes of a file: byte-order mark when present; otherwise NUL bytes near the start
    /// indicate UTF-16LE (regedit v5 exports without BOM); otherwise a <c>REGEDIT4</c> file is ANSI
    /// (the system code page, as Registry Editor writes it), and anything else strict UTF-8 with
    /// the ANSI code page as fallback. <paramref name="partial"/>: the bytes are only the start of
    /// the file (a multi-byte character may be cut at the end).
    /// </summary>
    public static string Decode(ReadOnlySpan<byte> bytes, bool partial = false)
    {
        if (bytes is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(bytes[2..]);
        if (bytes is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        if (bytes is [0xEF, 0xBB, 0xBF, ..]) return Encoding.UTF8.GetString(bytes[3..]);
        if (bytes[..Math.Min(bytes.Length, 512)].Contains((byte)0)) return Encoding.Unicode.GetString(bytes);

        var start = bytes.TrimStart(" \t\r\n"u8);
        var header = RegFileParser.Regedit4Header.Length;
        if (start.Length >= header && Ascii.EqualsIgnoreCase(start[..header], RegFileParser.Regedit4Header)) return AnsiText.Decode(bytes);

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: !partial).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return AnsiText.Decode(bytes);
        }
    }
}
