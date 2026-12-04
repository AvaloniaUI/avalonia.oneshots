using System;
using Avalonia;
using Avalonia.Media;

namespace BedsideMonitor.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .With(new FontManagerOptions
            {
                // Same fallback as the browser head, so a glyph missing from the
                // instrument fonts renders the same way on both.
                FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }]
            })
            .LogToTrace();
}
