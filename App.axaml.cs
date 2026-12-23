using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using RegCompare.ViewModels;
using RegCompare.Views;

namespace RegCompare;

/// <summary>The application: its main window, and the files given on the command line.</summary>
public partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var main = new MainWindowViewModel();
            desktop.MainWindow = new MainWindow { DataContext = main };

            // Files and folders given on the command line, or dropped on the exe's icon.
            if (desktop.Args is { Length: > 0 } args) _ = main.OpenAtStartAsync(args);
        }

        base.OnFrameworkInitializationCompleted();
    }
}
