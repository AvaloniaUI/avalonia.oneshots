using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using LinneaDental;
using LinneaDental.Services;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        StateStoreProvider.Current = new LocalStorageStore();
        return BuildAvaloniaApp()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                // A browser has no system fonts: everything falls back to the embedded Inter.
                DefaultFamilyName = "fonts:Inter#Inter",
                FontFallbacks = new[] { new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") } }
            })
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}

/// <summary>Keeps the clinic snapshot in the browser's local storage, so changes survive a reload.</summary>
internal sealed partial class LocalStorageStore : IStateStore
{
    private const string Key = "linnea-dental-atelier.clinic";

    public string? Load() => GetItem(Key);
    public void Save(string json) => SetItem(Key, json);
    public void Clear() => RemoveItem(Key);

    [JSImport("globalThis.localStorage.getItem")]
    private static partial string? GetItem(string key);

    [JSImport("globalThis.localStorage.setItem")]
    private static partial void SetItem(string key, string value);

    [JSImport("globalThis.localStorage.removeItem")]
    private static partial void RemoveItem(string key);
}
