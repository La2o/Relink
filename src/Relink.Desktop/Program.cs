using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls;

namespace Relink.Desktop;

public sealed class App : Application
{
    [STAThread]
    public static void Main(string[] args) => AppBuilder.Configure<App>()
        .UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);

    public override void Initialize()
    {
        RequestedThemeVariant = ThemeVariant.Default;
        ActualThemeVariantChanged += (_, _) => Ui.ApplyPalette(ActualThemeVariant == ThemeVariant.Dark);
        Ui.ApplyPalette(ActualThemeVariant == ThemeVariant.Dark);
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            bool probe = desktop.Args is ["--check-desktop"];
            var window = new MainWindow(probe ? null : desktop.Args?.FirstOrDefault(), autoStart: !probe);
            desktop.MainWindow = window;
            if (OperatingSystem.IsMacOS() && !probe) FinderMenu.Register(window.Inspect);
            if (probe)
            {
                // Exercise the installed OS window backend without loading user settings.
                window.Welcome();
                window.Opened += (_, _) => DispatcherTimer.RunOnce(() =>
                {
                    bool ready = window.IsVisible && window.Title == $"Relink {Updates.Current}" &&
                        window.GetVisualDescendants().OfType<TextBlock>()
                        .Any(t => t.Text == "Move a library" && t.Bounds.Width > 0);
                    Console.WriteLine(ready ? "Relink desktop ready" : "Relink desktop failed");
                    desktop.Shutdown(ready ? 0 : 1);
                }, TimeSpan.FromSeconds(1));
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
