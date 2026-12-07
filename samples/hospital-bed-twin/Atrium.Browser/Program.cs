using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using Atrium;
using Atrium.Models;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        // The live session is kept in localStorage, so a reload carries on where it stopped.
        AppServices.Store = new LocalStorageStore();
        AppServices.SetFullScreen = LocalStorageStore.FullScreen;

        return BuildAvaloniaApp()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                // A browser has no system fonts: any glyph the embedded faces lack falls back to the embedded Inter.
                FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }],
            })
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}
