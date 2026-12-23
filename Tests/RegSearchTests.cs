using RegCompare.Models;
using RegCompare.Services;
using Xunit;

namespace RegCompare.Tests;

public class RegSearchTests
{
    private static RegFile File(bool regedit4 = false) => new()
    {
        Path = @"C:\fake\a.reg",
        FileName = "a.reg",
        Modified = default,
        SizeBytes = 1_234_567,
        IsRegedit4 = regedit4,
        Data = new(StringComparer.OrdinalIgnoreCase)
        {
            [@"HKLM\Zeta\Contoso"] = Values(("", "\"b\""), ("Path", "\"C:\\\\Tools\"")),
            [@"HKLM\Zeta"] = Values(("Count", "dword:0000000a")),
            [@"HKLM\AB"] = Values(("zeta 2", "\"x\""), ("Zeta 1", "\"y\""), ("Bytes", "hex:0a,0b")),
            [@"HKLM\A\X"] = Values(("Multi", "hex(7):7a,00,65,00,74,00,61,00,00,00,00,00")),
        },
    };

    private static Dictionary<string, string> Values(params (string Name, string Raw)[] values) =>
        values.ToDictionary(static v => v.Name, static v => v.Raw, StringComparer.OrdinalIgnoreCase);

    private static string Found(string term) =>
        string.Join("; ", RegSearch.Find(File(), term).Select(static match => match.Values.Count == 0 ? match.KeyPath : $"{match.KeyPath}: {string.Join(", ", match.Values)}"));

    // Names and data as the grids show them, whatever the case; keys in tree order, values in alphabetical
    // order; no value named when only the path matches.
    [Theory]
    [InlineData("ZETA", @"HKLM\A\X: Multi; HKLM\AB: Zeta 1, zeta 2; HKLM\Zeta; HKLM\Zeta\Contoso")]
    [InlineData("(default)", @"HKLM\Zeta\Contoso: ")]
    [InlineData(@"c:\tools", @"HKLM\Zeta\Contoso: Path")]
    [InlineData("(10)", @"HKLM\Zeta: Count")]
    [InlineData("0x0000000A", @"HKLM\Zeta: Count")]
    [InlineData("hex:0a", @"HKLM\AB: Bytes")]
    [InlineData("dword", "")]
    [InlineData("nothing", "")]
    public void FindsWhatTheGridsShow(string term, string expected) => Assert.Equal(expected, Found(term));

    // The size has a decimal point, whatever the regional settings.
    [Fact]
    public void TheSize_IsWrittenTheSameEverywhere()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new("fr-FR");
        try { Assert.Equal("1.18 MB", File().DisplaySize); }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }
}
