using System.Runtime.InteropServices.JavaScript;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Browser;
using InfusionPumpSim;
using InfusionPumpSim.Services;

internal sealed partial class Program
{
    private static Task Main(string[] args)
    {
        ToneService.Player = new WebTonePlayer();
        return BuildAvaloniaApp()
            .WithInterFont()
            .WithAppFonts()
            .StartBrowserAppAsync("out");
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>();
}

/// <summary>Plays tones through the Web Audio function that main.js defines.</summary>
internal sealed partial class WebTonePlayer : ITonePlayer
{
    [JSImport("globalThis.pumpTone")]
    private static partial void PumpTone(double frequency, double milliseconds, double gain, double delayMilliseconds);

    public void Play(double frequency, double milliseconds, double gain, double delayMilliseconds) =>
        PumpTone(frequency, milliseconds, gain, delayMilliseconds);
}
