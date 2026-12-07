using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using CorVellum;

internal sealed partial class Program
{
    private static Task Main(string[] args) => BuildAvaloniaApp()
            .WithInterFont()
            .With(new Avalonia.Media.FontManagerOptions
            {
                FontFallbacks = [new Avalonia.Media.FontFallback { FontFamily = new Avalonia.Media.FontFamily("fonts:Inter#Inter") }]
            })
            .StartBrowserAppAsync("out", new BrowserPlatformOptions { RegisterAvaloniaServiceWorker = false });

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}