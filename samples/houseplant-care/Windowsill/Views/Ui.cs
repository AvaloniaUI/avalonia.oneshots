using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Windowsill.Models;

namespace Windowsill.Views;

/// <summary>Icon outlines on a 24 x 24 grid, drawn as vector paths so no icon font is needed.</summary>
public static class Icons
{
    public static Geometry Leaf { get; } = Geometry.Parse("M17,8C8,10 5.9,16.17 3.82,21.34L5.71,22L6.66,19.7C7.14,19.87 7.64,20 8,20C19,20 22,3 22,3C21,5 14,5.25 9,6.25C4,7.25 2,11.5 2,13.5C2,15.5 3.75,17.25 3.75,17.25C7,8 17,8 17,8Z");
    public static Geometry Pin { get; } = Geometry.Parse("M12,11.5A2.5,2.5 0 0,1 9.5,9A2.5,2.5 0 0,1 12,6.5A2.5,2.5 0 0,1 14.5,9A2.5,2.5 0 0,1 12,11.5M12,2A7,7 0 0,0 5,9C5,14.25 12,22 12,22C12,22 19,14.25 19,9A7,7 0 0,0 12,2Z");
    public static Geometry ChevronDown { get; } = Geometry.Parse("M7.41,8.58L12,13.17L16.59,8.58L18,10L12,16L6,10L7.41,8.58Z");
    public static Geometry Close { get; } = Geometry.Parse("M19,6.41L17.59,5L12,10.59L6.41,5L5,6.41L10.59,12L5,17.59L6.41,19L12,13.41L17.59,19L19,17.59L13.41,12L19,6.41Z");
    public static Geometry Check { get; } = Geometry.Parse("M21,7L9,19L3.5,13.5L4.91,12.09L9,16.17L19.59,5.59L21,7Z");
    public static Geometry Search { get; } = Geometry.Parse("M9.5,3A6.5,6.5 0 0,1 16,9.5C16,11.11 15.41,12.59 14.44,13.73L14.71,14H15.5L20.5,19L19,20.5L14,15.5V14.71L13.73,14.44C12.59,15.41 11.11,16 9.5,16A6.5,6.5 0 0,1 3,9.5A6.5,6.5 0 0,1 9.5,3M9.5,5C7,5 5,7 5,9.5C5,12 7,14 9.5,14C12,14 14,12 14,9.5C14,7 12,5 9.5,5Z");
    public static Geometry Locate { get; } = Geometry.Parse("M12,8A4,4 0 0,1 16,12A4,4 0 0,1 12,16A4,4 0 0,1 8,12A4,4 0 0,1 12,8M3.05,13H1V11H3.05C3.5,6.83 6.83,3.5 11,3.05V1H13V3.05C17.17,3.5 20.5,6.83 20.95,11H23V13H20.95C20.5,17.17 17.17,20.5 13,20.95V23H11V20.95C6.83,20.5 3.5,17.17 3.05,13M12,5A7,7 0 0,0 5,12A7,7 0 0,0 12,19A7,7 0 0,0 19,12A7,7 0 0,0 12,5Z");
    public static Geometry Shuffle { get; } = Geometry.Parse("M14.83,13.41L13.42,14.82L16.55,17.95L14.5,20H20V14.5L17.96,16.54L14.83,13.41M14.5,4L16.54,6.04L4,18.59L5.41,20L17.96,7.46L20,9.5V4M10.59,9.17L5.41,4L4,5.41L9.17,10.58L10.59,9.17Z");
    public static Geometry Flip { get; } = Geometry.Parse("M12,6V9L16,5L12,1V4A8,8 0 0,0 4,12C4,13.57 4.46,15.03 5.24,16.26L6.7,14.8C6.25,13.97 6,13 6,12A6,6 0 0,1 12,6M18.76,7.74L17.3,9.2C17.74,10.04 18,11 18,12A6,6 0 0,1 12,18V15L8,19L12,23V20A8,8 0 0,0 20,12C20,10.43 19.54,8.97 18.76,7.74Z");
    public static Geometry Thermometer { get; } = Geometry.Parse("M15,13V5A3,3 0 0,0 9,5V13A5,5 0 1,0 15,13M12,4A1,1 0 0,1 13,5V8H11V5A1,1 0 0,1 12,4Z");
    public static Geometry Drop { get; } = Geometry.Parse("M12,20A6,6 0 0,1 6,14C6,10 12,3.25 12,3.25C12,3.25 18,10 18,14A6,6 0 0,1 12,20Z");
    public static Geometry Mist { get; } = Geometry.Parse("M4,6H15V8H4Z M9,11H20V13H9Z M4,16H16V18H4Z");
    public static Geometry Probe { get; } = Geometry.Parse("M11,2H13V13H11Z M4,13H20V15H4Z M7,17H17V19H7Z M10,21H14V22.5H10Z");
    public static Geometry Rotate { get; } = Geometry.Parse("M17.65,6.35C16.2,4.9 14.21,4 12,4A8,8 0 0,0 4,12A8,8 0 0,0 12,20C15.73,20 18.84,17.45 19.73,14H17.65C16.83,16.33 14.61,18 12,18A6,6 0 0,1 6,12A6,6 0 0,1 12,6C13.66,6 15.14,6.69 16.22,7.78L13,11H20V4L17.65,6.35Z");
    public static Geometry Sparkle { get; } = Geometry.Parse("M12,2L14,10L22,12L14,14L12,22L10,14L2,12L10,10Z");
    public static Geometry Flask { get; } = Geometry.Parse("M9,2H15V4H14V8.5L19.6,18.2A2.5,2.5 0 0,1 17.4,22H6.6A2.5,2.5 0 0,1 4.4,18.2L10,8.5V4H9Z");
}

/// <summary>Maps care tiers, necessity tags and reminder kinds to their colours and icons.</summary>
public static class Looks
{
    private static IBrush Brush(string hex) => new ImmutableSolidColorBrush(Color.Parse(hex));

    private static readonly IBrush ThirstySolid = Brush("#B5482A");
    private static readonly IBrush CheckSolid = Brush("#9A6A16");
    private static readonly IBrush MistSolid = Brush("#3F7C7D");
    private static readonly IBrush RestSolid = Brush("#55764A");

    private static readonly IBrush ThirstySoft = Brush("#FFDBCF");
    private static readonly IBrush CheckSoft = Brush("#FBE3B4");
    private static readonly IBrush MistSoft = Brush("#D3E8E6");
    private static readonly IBrush RestSoft = Brush("#DDE8CF");

    private static readonly IBrush ThirstyInk = Brush("#5C1B08");
    private static readonly IBrush CheckInk = Brush("#4A3000");
    private static readonly IBrush MistInk = Brush("#0E3B3C");
    private static readonly IBrush RestInk = Brush("#1E3315");

    /// <summary>The strong colour for a tier: badges and accents.</summary>
    public static FuncValueConverter<CareTier, IBrush> TierSolid { get; } = new(tier => tier switch
    {
        CareTier.ThirstyNow => ThirstySolid,
        CareTier.CheckSoil => CheckSolid,
        CareTier.MistOnly => MistSolid,
        _ => RestSolid
    });

    /// <summary>The pale container colour for a tier.</summary>
    public static FuncValueConverter<CareTier, IBrush> TierSoft { get; } = new(tier => tier switch
    {
        CareTier.ThirstyNow => ThirstySoft,
        CareTier.CheckSoil => CheckSoft,
        CareTier.MistOnly => MistSoft,
        _ => RestSoft
    });

    /// <summary>Text colour that sits on a tier's pale container.</summary>
    public static FuncValueConverter<CareTier, IBrush> TierInk { get; } = new(tier => tier switch
    {
        CareTier.ThirstyNow => ThirstyInk,
        CareTier.CheckSoil => CheckInk,
        CareTier.MistOnly => MistInk,
        _ => RestInk
    });

    public static FuncValueConverter<Necessity, IBrush> NecessitySoft { get; } = new(necessity => necessity switch
    {
        Necessity.Essential => ThirstySoft,
        Necessity.Helpful => RestSoft,
        _ => Brush("#EFDFCB")
    });

    public static FuncValueConverter<Necessity, IBrush> NecessityInk { get; } = new(necessity => necessity switch
    {
        Necessity.Essential => ThirstyInk,
        Necessity.Helpful => RestInk,
        _ => Brush("#53433E")
    });

    public static FuncValueConverter<ReminderKind, Geometry> ReminderIcon { get; } = new(kind => kind switch
    {
        ReminderKind.Water => Icons.Drop,
        ReminderKind.Mist => Icons.Mist,
        ReminderKind.CheckSoil => Icons.Probe,
        ReminderKind.Rotate => Icons.Rotate,
        ReminderKind.Dust => Icons.Sparkle,
        ReminderKind.Feed => Icons.Flask,
        ReminderKind.Shelter => Icons.Thermometer,
        _ => Icons.Search
    });

    public static FuncValueConverter<ReminderKind, IBrush> ReminderAccent { get; } = new(kind => kind switch
    {
        ReminderKind.Water => ThirstySolid,
        ReminderKind.Mist => MistSolid,
        ReminderKind.CheckSoil => CheckSolid,
        ReminderKind.Shelter => ThirstySolid,
        ReminderKind.Feed => CheckSolid,
        _ => RestSolid
    });
}
