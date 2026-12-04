using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using Avalonia.Media;
using BedsideMonitor;
using BedsideMonitor.Services;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        Host.Services = new BrowserHostServices();
        return BuildAvaloniaApp()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                // A browser has no system fonts: anything the embedded instrument
                // fonts lack falls back to the embedded Inter.
                FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }]
            })
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}

/// <summary>Alarm tones through Web Audio and full screen through the Fullscreen API (see wwwroot/main.js).</summary>
internal sealed class BrowserHostServices : IHostServices
{
    public bool HasAudio => true;

    public void ToggleFullScreen() => Interop.ToggleFullscreen();

    public void PlayAlarmTone(int priority) => Interop.PlayTone(priority);
}

internal static partial class Interop
{
    [JSImport("globalThis.bedsideMonitor.playTone")]
    internal static partial void PlayTone(int priority);

    [JSImport("globalThis.bedsideMonitor.toggleFullscreen")]
    internal static partial void ToggleFullscreen();
}
