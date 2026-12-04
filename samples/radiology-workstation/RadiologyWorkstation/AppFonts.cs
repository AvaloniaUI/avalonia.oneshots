using Avalonia;
using Avalonia.Media;

namespace RadiologyWorkstation;

public static class AppFonts
{
    /// <summary>
    /// A browser has no system fonts, so any glyph the embedded interface fonts lack must
    /// come from an embedded fallback. Both heads call this.
    /// </summary>
    public static AppBuilder WithEmbeddedFontFallback(this AppBuilder builder) =>
        builder.With(new FontManagerOptions
        {
            FontFallbacks = [new FontFallback { FontFamily = new FontFamily("fonts:Inter#Inter") }],
        });
}
