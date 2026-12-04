using Avalonia;
using Avalonia.Media;

namespace FlightDispatch;

public static class AppFonts
{
    /// <summary>
    /// Registers Inter and makes it the fallback for glyphs the serif and mono faces lack
    /// (the route arrow, for one). A browser has no system fonts to fall back on, so without
    /// this those glyphs render as empty boxes in the WASM build.
    /// </summary>
    public static AppBuilder WithDispatchFonts(this AppBuilder builder) => builder
        .WithInterFont()
        .With(new FontManagerOptions
        {
            FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }]
        });
}
