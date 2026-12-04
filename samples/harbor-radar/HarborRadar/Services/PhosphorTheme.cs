using Avalonia;
using Avalonia.Media;

namespace HarborRadar.Services;

/// <summary>
/// A monochrome display has one colour, so a theme is that colour at a handful of brightness levels
/// plus a near-black screen. The values replace the application resources of the same names, and
/// everything bound with DynamicResource follows.
/// </summary>
public sealed class PhosphorTheme(Application application) : IPhosphorTheme
{
    public void Apply(Phosphor phosphor)
    {
        var (glow, screen, panel) = phosphor == Phosphor.Amber
            ? (Color.Parse("#FFB52E"), Color.Parse("#0B0703"), Color.Parse("#150D04"))
            : (Color.Parse("#4CFF7A"), Color.Parse("#030B06"), Color.Parse("#07150C"));

        var resources = application.Resources;
        resources["PhosphorColor"] = glow;
        resources["ScreenColor"] = screen;
        resources["PhBright"] = Shade(glow, 1);
        resources["PhMid"] = Shade(glow, 0.66);
        resources["PhDim"] = Shade(glow, 0.38);
        resources["PhFaint"] = Shade(glow, 0.17);
        resources["PhGhost"] = Shade(glow, 0.08);
        resources["ScreenBg"] = new SolidColorBrush(screen).ToImmutable();
        resources["PanelBg"] = new SolidColorBrush(panel).ToImmutable();
    }

    private static IBrush Shade(Color color, double opacity) =>
        new SolidColorBrush(Color.FromArgb((byte)(opacity * 255), color.R, color.G, color.B)).ToImmutable();
}
