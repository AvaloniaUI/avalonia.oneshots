using System.Globalization;
using Avalonia;
using Avalonia.Media;

namespace Lumenscope.Controls;

/// <summary>Fonts, colours and text helpers shared by the custom-drawn controls.</summary>
public static class Ink
{
    public static readonly FontFamily Serif = new("avares://Lumenscope/Assets/Fonts#Spectral");
    public static readonly FontFamily Mono = new("avares://Lumenscope/Assets/Fonts#IBM Plex Mono");
    public static readonly FontFamily Hand = new("avares://Lumenscope/Assets/Fonts#Patrick Hand");
    public static readonly FontFamily Sans = new("fonts:Inter#Inter");

    public static readonly Color Parchment = Color.Parse("#F4EDE1");
    public static readonly Color Paper = Color.Parse("#FBF7F0");
    public static readonly Color Plum = Color.Parse("#3B1F3A");
    public static readonly Color PlumSoft = Color.Parse("#6E4F69");
    public static readonly Color Mauve = Color.Parse("#E3D3D8");
    public static readonly Color RoseGold = Color.Parse("#B76E5D");
    public static readonly Color RoseGoldLight = Color.Parse("#D9A797");

    public static readonly IBrush PlumBrush = new SolidColorBrush(Plum);
    public static readonly IBrush PlumSoftBrush = new SolidColorBrush(PlumSoft);
    public static readonly IBrush PaperBrush = new SolidColorBrush(Paper);
    public static readonly IBrush PaperGlass = new SolidColorBrush(Color.FromArgb(222, 251, 247, 240));
    public static readonly IBrush RoseBrush = new SolidColorBrush(RoseGold);
    public static readonly IBrush White = Brushes.White;

    public static FormattedText Text(string s, FontFamily family, double size, IBrush brush, FontWeight weight = FontWeight.Normal,
        FontStyle style = FontStyle.Normal) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface(family, style, weight), size, brush);

    public static Color WithAlpha(Color c, double a) => Color.FromArgb((byte)(a * 255), c.R, c.G, c.B);
}
