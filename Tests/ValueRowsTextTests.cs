using RegCompare.Models;
using RegCompare.Services;
using RegCompare.ViewModels;
using Xunit;

namespace RegCompare.Tests;

public class ValueRowsTextTests
{
    private static readonly RegFile File = new() { Path = "", FileName = "", Modified = default, SizeBytes = 0, Data = [] };

    /// <summary>A row with that data, of the type its .reg spelling says.</summary>
    private static ValueRowViewModel Row(string name, string raw) => new(name, raw, File);

    private const string AbCd = "hex(7):61,00,62,00,00,00,63,00,64,00,00,00,00,00";

    // One line per row, tab-separated; a field with a line break, a tab or a quote stays in one
    // spreadsheet cell: in double quotes, its own doubled.
    [Fact]
    public void Rows_AreTabSeparated_AndQuotedWhenNeeded()
    {
        var text = ValueRowsText.Rows(
        [
            Row("", "\"plain\""),
            Row("Multi", AbCd),
            Row("Say", "\"a \\\"word\\\"\""),
        ]);

        Assert.Equal("(Default)\tSZ\tplain\nMulti\tMULTI_SZ\t\"ab\ncd\"\nSay\tSZ\t\"a \"\"word\"\"\"", text);
    }

    // Names read as in Registry Editor: "(Default)" for the default value, no .reg escapes.
    [Theory]
    [InlineData("", "(Default)")]
    [InlineData("(Default)", "(Default)")]
    [InlineData("C:\\\\Windows\\\\notepad.exe", "C:\\Windows\\notepad.exe")]
    [InlineData("say \\\"hi\\\"", "say \"hi\"")]
    public void DisplayName_IsTheNameAsRegistryEditorShowsIt(string name, string shown)
    {
        Assert.Equal(shown, RegTypeFormatter.GetDisplayName(name));
    }

    // A single name or datum is copied as it is; several, one per line, quoted when needed.
    [Fact]
    public void NamesAndData_OneValueAsItIs_SeveralQuotedWhenNeeded()
    {
        Assert.Equal("ab\ncd", ValueRowsText.Data([Row("Multi", AbCd)]));
        Assert.Equal("x\n\"ab\ncd\"", ValueRowsText.Data([Row("A", "\"x\""), Row("Multi", AbCd)]));
        Assert.Equal("(Default)\nA", ValueRowsText.Names([Row("", "\"x\""), Row("A", "\"y\"")]));
    }
}
