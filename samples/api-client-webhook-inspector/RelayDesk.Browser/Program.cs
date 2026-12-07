using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using RelayDesk;

internal sealed partial class Program
{
    private static Task Main(string[] args) => BuildAvaloniaApp()
            .WithInterFont()
            .With(new Avalonia.Media.FontManagerOptions { FontFallbacks = [new Avalonia.Media.FontFallback { FontFamily = "fonts:Inter#Inter" }] })
            .StartBrowserAppAsync("out");

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}