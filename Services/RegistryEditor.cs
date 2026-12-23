using System.Diagnostics;
using System.Security;
using Microsoft.Win32;

namespace RegCompare.Services;

/// <summary>
/// Opens Registry Editor at a key, in a window of its own (<c>regedit /m</c>). It takes no key as an argument: it
/// opens at the last one it showed, which it keeps in the registry (<c>LastKey</c>) and writes again when it closes.
/// The key goes there first. Nothing else of the registry is written.
/// </summary>
public static class RegistryEditor
{
    private const string Settings = @"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit";

    /// <summary>By their names, and by the short ones that a file written by hand may have: Registry Editor knows both.</summary>
    private static readonly Dictionary<string, RegistryKey> Hives = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HKEY_LOCAL_MACHINE"] = Registry.LocalMachine,
        ["HKLM"] = Registry.LocalMachine,
        ["HKEY_CURRENT_USER"] = Registry.CurrentUser,
        ["HKCU"] = Registry.CurrentUser,
        ["HKEY_CLASSES_ROOT"] = Registry.ClassesRoot,
        ["HKCR"] = Registry.ClassesRoot,
        ["HKEY_USERS"] = Registry.Users,
        ["HKU"] = Registry.Users,
        ["HKEY_CURRENT_CONFIG"] = Registry.CurrentConfig,
        ["HKCC"] = Registry.CurrentConfig,
    };

    /// <summary>
    /// Open Registry Editor at a key or, when this computer has no such key, at the nearest one above it. Blocks
    /// while the UAC prompt waits for its answer; throws when it is refused.
    /// </summary>
    /// <returns>The key it opens at; null, and nothing is opened, when the path starts with no hive.</returns>
    public static string? Show(string path)
    {
        if (Nearest(path) is not { } key) return null;
        using (var settings = Registry.CurrentUser.CreateSubKey(Settings)) settings.SetValue("LastKey", key);
        var editor = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "regedit.exe");
        using var process = Process.Start(new ProcessStartInfo(editor, "/m") { UseShellExecute = true });
        return key;
    }

    /// <summary>The key at that path in the registry of this computer, or the nearest one above it; null when the path starts with no hive.</summary>
    internal static string? Nearest(string path)
    {
        // [-HKEY_…] deletes the key whose path follows.
        path = path.TrimStart('-');
        var hiveEnd = path.IndexOf('\\') is > 0 and var first ? first : path.Length;
        if (!Hives.TryGetValue(path[..hiveEnd], out var hive)) return null;
        while (path.Length > hiveEnd && !Exists(hive, path[(hiveEnd + 1)..])) path = path[..path.LastIndexOf('\\')];
        return path;
    }

    private static bool Exists(RegistryKey hive, string path)
    {
        try
        {
            using var key = hive.OpenSubKey(path);
            return key is not null;
        }
        catch (SecurityException)
        {
            // It is there, but closed to this user.
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            // Not a name that a key can have, or a key being deleted.
            return false;
        }
    }
}
