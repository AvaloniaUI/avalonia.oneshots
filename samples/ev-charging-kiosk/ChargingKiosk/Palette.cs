using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace ChargingKiosk;

/// <summary>The kiosk's colour identity, shared by view models and custom-drawn controls.</summary>
public static class Palette
{
    public static readonly Color UltraColor = Color.Parse("#1C2BE6");
    public static readonly Color DeepColor = Color.Parse("#0B1173");
    public static readonly Color InkColor = Color.Parse("#080C4A");
    public static readonly Color CreamColor = Color.Parse("#F7EFDC");
    public static readonly Color AcidColor = Color.Parse("#C8FF2E");
    public static readonly Color CoralColor = Color.Parse("#FF5C3D");
    public static readonly Color SkyColor = Color.Parse("#5B6BFF");

    public static readonly IImmutableSolidColorBrush Ultra = new ImmutableSolidColorBrush(UltraColor);
    public static readonly IImmutableSolidColorBrush Deep = new ImmutableSolidColorBrush(DeepColor);
    public static readonly IImmutableSolidColorBrush Ink = new ImmutableSolidColorBrush(InkColor);
    public static readonly IImmutableSolidColorBrush Cream = new ImmutableSolidColorBrush(CreamColor);
    public static readonly IImmutableSolidColorBrush Acid = new ImmutableSolidColorBrush(AcidColor);
    public static readonly IImmutableSolidColorBrush Coral = new ImmutableSolidColorBrush(CoralColor);
    public static readonly IImmutableSolidColorBrush Sky = new ImmutableSolidColorBrush(SkyColor);

    public static readonly FontFamily Inter = new("fonts:Inter#Inter");

    public static IImmutableSolidColorBrush Alpha(Color c, double opacity)
        => new ImmutableSolidColorBrush(c, opacity);
}
