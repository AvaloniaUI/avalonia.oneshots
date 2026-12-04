using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace TrailCrew.Theme;

/// <summary>Brushes the view models hand to the views for status colours. Mirrors the colours in App.axaml.</summary>
public static class Palette
{
    public static readonly IBrush Teal = B("#00E6C3");
    public static readonly IBrush TealSoft = B("#2600E6C3");
    public static readonly IBrush Amber = B("#FFB224");
    public static readonly IBrush AmberSoft = B("#2EFFB224");
    public static readonly IBrush Coral = B("#FF6B6B");
    public static readonly IBrush CoralSoft = B("#2EFF6B6B");
    public static readonly IBrush Muted = B("#8FA3B5");
    public static readonly IBrush MutedSoft = B("#248FA3B5");
    public static readonly IBrush Dim = B("#5F7386");
    public static readonly IBrush Ink = B("#0A0E13");
    public static readonly IBrush Stroke = B("#2B3B4E");
    public static readonly IBrush Transparent = B("#00000000");

    private static readonly IBrush[] Avatars =
    [
        B("#00E6C3"), B("#FFB224"), B("#FF8A7A"), B("#7CC4FF"),
        B("#B79CFF"), B("#8BE28B"), B("#FFA06B"), B("#F58FBD"),
    ];

    public static IBrush Avatar(int index) => Avatars[index % Avatars.Length];

    private static IBrush B(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));
}
