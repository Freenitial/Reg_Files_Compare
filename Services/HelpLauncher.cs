using System.Diagnostics;

namespace RegCompare.Services;

/// <summary>
/// Opens the documentation in the default browser. The page (docs/help.html, English and French) is in the
/// executable: it is written to %TEMP%\Reg_Files_Compare\, on every opening for it to be that of the running
/// version, then opened. Nothing is downloaded.
/// </summary>
public static class HelpLauncher
{
    /// <summary>Its name in the executable (RegCompare.csproj).</summary>
    private const string Resource = "help.html";

    private const string FileName = "REG Files Compare - Help.html";

    /// <summary>Where the page shows the version.</summary>
    private const string VersionMark = "{{VERSION}}";

    /// <summary>The version of the application, "1.2.3".</summary>
    public static string Version { get; } = typeof(HelpLauncher).Assembly.GetName().Version!.ToString(3);

    /// <summary>Write the page and open it. Throws when either fails.</summary>
    public static void Open()
    {
        var page = WritePage(Path.Combine(Path.GetTempPath(), "Reg_Files_Compare"));
        using var browser = Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
    }

    /// <summary>Write the page into a folder, and give its path.</summary>
    public static string WritePage(string folder)
    {
        using var resource = new StreamReader(typeof(HelpLauncher).Assembly.GetManifestResourceStream(Resource)!);
        var html = resource.ReadToEnd().Replace(VersionMark, Version, StringComparison.Ordinal);

        Directory.CreateDirectory(folder);
        var page = Path.Combine(folder, FileName);
        try
        {
            File.WriteAllText(page, html);
        }
        catch (IOException) when (File.Exists(page))
        {
            // Another instance writes the same page right now: that one is opened.
        }
        return page;
    }
}
