using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using FerroDue;

internal sealed partial class Program
{
    [JSImport("globalThis.ferroMemory.load")]
    internal static partial string? Load();
    [JSImport("globalThis.ferroMemory.save")]
    internal static partial void Save(string data);

    private static Task Main(string[] args)
    {
        RecipeStorage.ReadBrowser = Load;
        RecipeStorage.WriteBrowser = Save;
        return AppBuilder.Configure<App>().WithInterFont()
            .With(new FontManagerOptions { FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }] })
            .StartBrowserAppAsync("out");
    }
}
