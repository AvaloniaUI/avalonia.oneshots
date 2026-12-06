using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace InfusionPumpSim.Services;

/// <summary>Plays a short tone. The browser head supplies a Web Audio implementation.</summary>
public interface ITonePlayer
{
    void Play(double frequency, double milliseconds, double gain, double delayMilliseconds);
}

public static class ToneService
{
    public static ITonePlayer? Player { get; set; }
    public static bool IsAvailable => Player != null;

    public static void Play(double frequency, double milliseconds, double gain, double delayMilliseconds)
    {
        try
        {
            Player?.Play(frequency, milliseconds, gain, delayMilliseconds);
        }
        catch
        {
            // Audio is optional feedback; a failure must never disturb the simulation.
        }
    }
}

public static class AppFonts
{
    public const string Ui = "avares://InfusionPumpSim/Assets/Fonts#Lato";
    public const string Numeric = "fonts:Inter#Inter";

    /// <summary>Makes Lato the default face and Inter the fallback, so no glyph falls back to a system font.</summary>
    public static AppBuilder WithAppFonts(this AppBuilder builder) =>
        builder.With(new FontManagerOptions
        {
            DefaultFamilyName = Ui,
            FontFallbacks = new[] { new FontFallback { FontFamily = new FontFamily(Numeric) } },
        });
}

/// <summary>The device palette, shared by view models and custom-drawn controls.</summary>
public static class Palette
{
    public static readonly Color InkColor = Color.Parse("#12414F");
    public static readonly Color ChannelAColor = Color.Parse("#179C97");
    public static readonly Color ChannelBColor = Color.Parse("#5B66C9");
    public static readonly Color AmberColor = Color.Parse("#E0961A");
    public static readonly Color RedColor = Color.Parse("#D23A3A");
    public static readonly Color TealColor = Color.Parse("#1C9A96");

    public static readonly IBrush Ink = Solid("#12414F");
    public static readonly IBrush InkSoft = Solid("#4E6E78");
    public static readonly IBrush InkFaint = Solid("#8AA2A9");
    public static readonly IBrush Line = Solid("#CCD5D4");
    public static readonly IBrush Recess = Solid("#E1E6E5");
    public static readonly IBrush Surface = Solid("#F9FBFA");
    public static readonly IBrush Teal = Solid("#1C9A96");
    public static readonly IBrush TealSoft = Solid("#D7EEEC");
    public static readonly IBrush ChannelA = Solid("#179C97");
    public static readonly IBrush ChannelASoft = Solid("#D5EEEC");
    public static readonly IBrush ChannelB = Solid("#5B66C9");
    public static readonly IBrush ChannelBSoft = Solid("#E0E3F7");
    public static readonly IBrush Amber = Solid("#E0961A");
    public static readonly IBrush AmberSoft = Solid("#FBEBC9");
    public static readonly IBrush AmberInk = Solid("#8A5A06");
    public static readonly IBrush Red = Solid("#D23A3A");
    public static readonly IBrush RedSoft = Solid("#F9DAD7");
    public static readonly IBrush RedInk = Solid("#96201F");
    public static readonly IBrush LedOff = Solid("#C9CFCC");
    public static readonly IBrush White = Solid("#FFFFFF");

    public static IBrush Solid(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));
    public static IBrush Solid(Color color, double opacity = 1) => new ImmutableSolidColorBrush(color, opacity);
}
