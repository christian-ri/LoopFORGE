global using Drawing = LoopForge.Exchange.Drawing;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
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
            var window = new Workspace();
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

internal sealed partial class Workspace
{
    public async Task Smoke(string folder)
    {
        async Task Shot(string name)
        {
            await Dispatcher.UIThread.InvokeAsync(() => { },DispatcherPriority.Background);
            var view = (Control)Content!;
            view.UpdateLayout();
            using var image = new RenderTargetBitmap(new PixelSize((int)view.Bounds.Width,(int)view.Bounds.Height),new Vector(96,96));
            image.Render(view);
            using var file = File.Open(Path.Combine(folder,name+".png"),FileMode.CreateNew);
            image.Save(file);
        }
        await Shot("desktop");
        var root = Path.Combine(folder,"report");
        EngineExport(root);
        foreach (var ext in new[] {"ifc","dxf"})
        {
            await Load(Path.Combine(root,"panel."+ext));
            if (drawing?.Lines.Length != 2) throw new InvalidDataException(ext);
            await Shot(ext);
        }
        await Load(Path.Combine(root,"project.loopforge"));
        if (run.DesignSha256!=LoopForge.Application.Engine.Calculate(Demo()).DesignSha256)throw new InvalidDataException("Project replay changed the design.");
        await Apply(Model with {AcceptedDiameterM=.019},1);
        if (!run.Input.Links.OfType<LoopForge.Core.Pipe>().Any(p=>p.DiameterM==.019))
            throw new InvalidDataException("Size selection failed.");
        await Shot("design");
        Section(2);
        await Shot("floor");
        Section(4);
        await Shot("work");
    }
}
