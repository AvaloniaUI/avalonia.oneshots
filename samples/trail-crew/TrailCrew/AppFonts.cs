using Avalonia;
using Avalonia.Media;

namespace TrailCrew;

public static class AppFonts
{
    private const string Inter = "fonts:Inter#Inter";

    /// <summary>
    /// Uses the embedded Inter font everywhere and as the fallback. A browser has no system
    /// fonts, so every glyph the app shows has to come from a font shipped with it.
    /// </summary>
    public static AppBuilder WithCrewFonts(this AppBuilder builder) => builder
        .WithInterFont()
        .With(new FontManagerOptions
        {
            DefaultFamilyName = Inter,
            FontFallbacks = [new FontFallback { FontFamily = new FontFamily(Inter) }],
        });
}
