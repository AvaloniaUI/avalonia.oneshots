using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Sonarada;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        BrowserServices.Connect();
        return BuildAvaloniaApp()
            .WithInterFont()
            .With(new Avalonia.Media.FontManagerOptions { FontFallbacks = [new Avalonia.Media.FontFallback { FontFamily = new Avalonia.Media.FontFamily("fonts:Inter#Inter") }] })
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}