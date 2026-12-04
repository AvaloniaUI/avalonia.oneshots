using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using HarborRadar;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        // In the browser the harbour backend keeps its data in localStorage, so a reload resumes the plot.
        App.Store = new LocalStorageStore();

        return BuildAvaloniaApp()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                // A browser has no system fonts: everything falls back to the embedded Inter.
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }],
            })
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}
