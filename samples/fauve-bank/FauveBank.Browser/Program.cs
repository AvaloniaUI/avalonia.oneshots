using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using FauveBank;
using FauveBank.Services;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        AppServices.Store = new BrowserStateStore();
        return BuildAvaloniaApp()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks = new[] { new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") } }
            })
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}

/// <summary>Keeps the user's changes in the browser's localStorage, through two functions defined in main.js.</summary>
internal sealed partial class BrowserStateStore : IStateStore
{
    public string? Load() => LoadState();

    public void Save(string json) => SaveState(json);

    [JSImport("globalThis.fauveStore.load")]
    private static partial string? LoadState();

    [JSImport("globalThis.fauveStore.save")]
    private static partial void SaveState(string json);
}
