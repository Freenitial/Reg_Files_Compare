using RegCompare.Services;
using Xunit;

namespace RegCompare.Tests;

/// <summary>Where Registry Editor is opened, for keys that every Windows has or lacks.</summary>
public class RegistryEditorTests
{
    [Theory]
    [InlineData(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion")]
    [InlineData(@"HKEY_CLASSES_ROOT\MIME\Database\Content Type\text/html", @"HKEY_CLASSES_ROOT\MIME\Database\Content Type\text/html")]
    [InlineData(@"hkcu\software", @"hkcu\software")]
    [InlineData("HKEY_USERS", "HKEY_USERS")]
    // A key that this computer lacks: the nearest one above it.
    [InlineData(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\No such key\Below", @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft")]
    [InlineData(@"HKEY_LOCAL_MACHINE\No such key", "HKEY_LOCAL_MACHINE")]
    // [-HKEY_…] names the key to delete.
    [InlineData(@"-HKEY_LOCAL_MACHINE\SOFTWARE", @"HKEY_LOCAL_MACHINE\SOFTWARE")]
    // Closed to the user who runs the tests, but there.
    [InlineData(@"HKEY_LOCAL_MACHINE\SECURITY", @"HKEY_LOCAL_MACHINE\SECURITY")]
    // No key of the registry at all.
    [InlineData(@"C:\Windows", null)]
    [InlineData("", null)]
    public void Nearest_IsTheKey_OrTheOneAboveIt(string path, string? expected) => Assert.Equal(expected, RegistryEditor.Nearest(path));

    // A name longer than a key can have.
    [Fact]
    public void Nearest_OfAnImpossibleName_IsTheKeyAbove() =>
        Assert.Equal(@"HKEY_CURRENT_USER\Software", RegistryEditor.Nearest(@"HKEY_CURRENT_USER\Software\" + new string('x', 300)));
}
