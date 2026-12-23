using Avalonia;
using Avalonia.Media.Fonts;

namespace RegCompare;

/// <summary>The entry point.</summary>
internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    /// <summary>The application, for <see cref="Main"/> and for the XAML previewer, which looks for this method.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // In software: no GPU, driver, OpenGL, ANGLE or Vulkan is needed, and the linker leaves their part
            // of Skia out. Lists and texts ask for no more.
            .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
            .WithInter()
            .LogToTrace();

    /// <summary>
    /// Inter, the font of the Fluent theme, in the two weights that the application uses. The package
    /// Avalonia.Fonts.Inter has six: they would add 1.2 MB to the exe.
    /// </summary>
    internal static AppBuilder WithInter(this AppBuilder builder) =>
        builder.ConfigureFonts(static fonts => fonts.AddFontCollection(
            new EmbeddedFontCollection(new Uri("fonts:Inter"), new Uri("avares://Reg_Files_Compare/Assets"))));
}
