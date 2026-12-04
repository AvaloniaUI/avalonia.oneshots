using Avalonia.Media;

namespace ForecastPlanner.Controls;

/// <summary>
/// Stroke icons on a 24 x 24 grid, drawn by <see cref="LineIcon"/>. Geometry is used instead of an icon
/// font so nothing depends on glyphs a browser may not have.
/// </summary>
public static class Icons
{
    public static Geometry Menu { get; } = Parse("M4 7H20 M4 12H20 M4 17H20");
    public static Geometry Back { get; } = Parse("M14.5 5L7.5 12L14.5 19 M8 12H20");
    public static Geometry ChevronDown { get; } = Parse("M6 9L12 15L18 9");
    public static Geometry ChevronRight { get; } = Parse("M9 6L15 12L9 18");
    public static Geometry Search { get; } = Parse("M11 4A7 7 0 1 0 11 18A7 7 0 1 0 11 4Z M16.2 16.2L20 20");
    public static Geometry Cloud { get; } = Parse("M7 18.5H17A4.2 4.2 0 0 0 17.6 10.1A6 6 0 0 0 6.1 11.2A3.7 3.7 0 0 0 7 18.5Z");
    public static Geometry Today { get; } = Parse("M4 11L12 4L20 11V20H14.5V14H9.5V20H4Z");
    public static Geometry Clock { get; } = Parse("M12 3A9 9 0 1 0 12 21A9 9 0 1 0 12 3Z M12 7V12L15.5 14");
    public static Geometry Calendar { get; } = Parse("M4 6H20V20H4Z M4 10.5H20 M8 3.5V7.5 M16 3.5V7.5");
    public static Geometry Clipboard { get; } = Parse("M8.5 5H6V21H18V5H15.5 M9 3H15V7H9Z M9 12H15 M9 16H13");
    public static Geometry Checklist { get; } = Parse("M4 7L6 9L9.5 5 M4 16L6 18L9.5 14 M13 7H20 M13 16H20");
    public static Geometry Week { get; } = Parse("M4 5H20V19H4Z M9.3 5V19 M14.7 5V19");
    public static Geometry Pin { get; } = Parse("M12 21C12 21 5 14.6 5 9.6A7 7 0 0 1 19 9.6C19 14.6 12 21 12 21Z M12 7.2A2.5 2.5 0 1 0 12 12.2A2.5 2.5 0 1 0 12 7.2Z");
    public static Geometry Settings { get; } = Parse("M4 7H10 M14 7H20 M12 5V9 M4 17H8 M12 17H20 M10 15V19");
    public static Geometry Plus { get; } = Parse("M12 5V19 M5 12H19");
    public static Geometry Close { get; } = Parse("M6 6L18 18 M18 6L6 18");
    public static Geometry Check { get; } = Parse("M5 12.5L10 17.5L19 7");
    public static Geometry Refresh { get; } = Parse("M19 12A7 7 0 1 1 16.4 6.6 M17 3V7H13");
    public static Geometry Sun { get; } = Parse("M12 8A4 4 0 1 0 12 16A4 4 0 1 0 12 8Z M12 2V4 M12 20V22 M2 12H4 M20 12H22 M4.9 4.9L6.3 6.3 M17.7 17.7L19.1 19.1 M4.9 19.1L6.3 17.7 M17.7 6.3L19.1 4.9");
    public static Geometry Moon { get; } = Parse("M20 14.5A8 8 0 1 1 9.5 4A6.5 6.5 0 0 0 20 14.5Z");
    public static Geometry Wind { get; } = Parse("M3 9H13.5A2.8 2.8 0 1 0 10.8 5.6 M3 14H17.5A2.8 2.8 0 1 1 14.8 17.4 M3 19H8");
    public static Geometry Drop { get; } = Parse("M12 3C12 3 6 10 6 14.5A6 6 0 0 0 18 14.5C18 10 12 3 12 3Z");
    public static Geometry Gauge { get; } = Parse("M4 16.5A8 8 0 1 1 20 16.5 M12 16L16 9.5");
    public static Geometry Eye { get; } = Parse("M2 12C5 6.6 8.5 5 12 5C15.5 5 19 6.6 22 12C19 17.4 15.5 19 12 19C8.5 19 5 17.4 2 12Z M12 9A3 3 0 1 0 12 15A3 3 0 1 0 12 9Z");
    public static Geometry Sunrise { get; } = Parse("M3 19H21 M6 19A6 6 0 0 1 18 19 M12 4V10 M9 6.8L12 4L15 6.8");
    public static Geometry Sunset { get; } = Parse("M3 19H21 M6 19A6 6 0 0 1 18 19 M12 10V4 M9 7.2L12 10L15 7.2");
    public static Geometry Thermometer { get; } = Parse("M10 4.5A2 2 0 0 1 14 4.5V13.6A4 4 0 1 1 10 13.6Z M12 10V16");
    public static Geometry Umbrella { get; } = Parse("M3 12A9 9 0 0 1 21 12Z M12 12V18.5A2 2 0 0 0 16 18.5 M12 3V2");
    public static Geometry Star { get; } = Parse("M12 3.5L14.6 9L20.5 9.7L16.1 13.8L17.3 19.7L12 16.7L6.7 19.7L7.9 13.8L3.5 9.7L9.4 9Z");
    public static Geometry Trash { get; } = Parse("M5 7H19 M9 7V4H15V7 M7 7L8 20H16L17 7");
    public static Geometry Sparkle { get; } = Parse("M12 3L13.8 9.2L20 11L13.8 12.8L12 19L10.2 12.8L4 11L10.2 9.2Z");

    private static Geometry Parse(string data) => StreamGeometry.Parse(data);
}
