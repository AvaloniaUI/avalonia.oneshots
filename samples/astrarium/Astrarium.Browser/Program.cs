using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using System.Runtime.InteropServices.JavaScript;
using Astrarium.Views;
using Astrarium;

internal sealed partial class Program
{
    [JSImport("setObservationMode", "observatory")]
    internal static partial void SetObservationMode(bool enabled, [JSMarshalAs<JSType.Function>] System.Action exited);

    private static Task Main(string[] args)
    {
        MainView.BrowserImmersion = SetObservationMode;
        return BuildAvaloniaApp()
            .WithInterFont()
            .With(new Avalonia.Media.FontManagerOptions { FontFallbacks = [new Avalonia.Media.FontFallback { FontFamily = "fonts:Inter#Inter" }] })
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}