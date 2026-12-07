using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using Quartermaster;
using Quartermaster.Models;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        // In the browser the change log is kept in localStorage, so a reload resumes where the user left off.
        AppServices.State = new LocalStorageStore();

        return BuildAvaloniaApp()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                // A browser has no system fonts: anything the embedded faces lack falls back to the embedded Inter.
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }],
            })
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}
