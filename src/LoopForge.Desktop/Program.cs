global using Drawing = LoopForge.Exchange.Drawing;
using System.Globalization;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;

namespace LoopForge.Desktop;

public sealed class App : Avalonia.Application
{
    [STAThread]
    public static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        return AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().StartWithClassicDesktopLifetime(args);
    }

    public override void Initialize()
    {
        RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light;
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new Workspace(desktop.Args is ["--smoke",var dir] ? Path.Combine(dir,"preferences"):null);
            desktop.MainWindow = window;
            if (desktop.Args is ["--smoke",var folder])
            {
                window.Opened += (_,_) => Dispatcher.UIThread.Post(async () =>
                {
                    try
                    {
                        Directory.CreateDirectory(folder);
                        await window.Smoke(folder);
                        desktop.Shutdown(0);
                    }
                    catch (Exception ex)
                    {
                        File.WriteAllText(Path.Combine(folder,"error.txt"),ex.ToString());
                        desktop.Shutdown(1);
                    }
                },DispatcherPriority.Background);
            }
            else if (desktop.Args is [var path] && File.Exists(path)) window.Opened += async (_,_) => await window.OpenPath(path);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
