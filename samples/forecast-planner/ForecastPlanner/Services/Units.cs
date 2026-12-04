using System;
using System.Globalization;
using ForecastPlanner.Models;

namespace ForecastPlanner.Services;

public enum WindUnit
{
    KilometresPerHour,
    MilesPerHour,
    MetresPerSecond
}

/// <summary>Formats model values (always metric) for display in the units the user picked.</summary>
public sealed class Units
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    private static readonly string[] Compass = ["N", "NE", "E", "SE", "S", "SW", "W", "NW"];

    public bool Fahrenheit { get; set; }
    public WindUnit Wind { get; set; }
    public bool Use24Hour { get; set; } = true;

    public string TempSymbol => Fahrenheit ? "°F" : "°C";

    public string WindSymbol => Wind switch
    {
        WindUnit.MilesPerHour => "mph",
        WindUnit.MetresPerSecond => "m/s",
        _ => "km/h"
    };

    // Adding zero turns the negative zero that rounding -0.4 gives into plain zero, so it never prints as "-0".
    public double TempValue(double celsius) => Math.Round(Fahrenheit ? celsius * 9 / 5 + 32 : celsius) + 0.0;

    public string Temp(double celsius) => TempValue(celsius).ToString("0", Culture) + "°";

    public double WindValue(double kph) => Math.Round(Wind switch
    {
        WindUnit.MilesPerHour => kph * 0.621371,
        WindUnit.MetresPerSecond => kph / 3.6,
        _ => kph
    });

    public string WindSpeed(double kph) => WindValue(kph).ToString("0", Culture) + " " + WindSymbol;

    public string Time(DateTime time) =>
        Use24Hour ? time.ToString("HH:mm", Culture) : time.ToString("h:mm tt", Culture);

    public string Hour(DateTime time) =>
        Use24Hour ? time.ToString("HH:00", Culture) : time.ToString("h tt", Culture);

    /// <summary>A short, unique-per-day label for chart axes.</summary>
    public string HourTick(DateTime time) =>
        Use24Hour ? time.ToString("HH", Culture) : time.ToString("htt", Culture).ToLowerInvariant();

    public static string Direction(int degrees) => Compass[(int)Math.Round(degrees / 45.0) % 8];

    public static string Describe(WeatherCondition condition, bool isNight = false) => condition switch
    {
        WeatherCondition.Clear => isNight ? "Clear night" : "Sunny",
        WeatherCondition.PartlyCloudy => "Partly cloudy",
        WeatherCondition.Cloudy => "Overcast",
        WeatherCondition.Fog => "Fog",
        WeatherCondition.Drizzle => "Light showers",
        WeatherCondition.Rain => "Rain",
        WeatherCondition.Thunderstorm => "Thunderstorms",
        WeatherCondition.Snow => "Snow",
        _ => ""
    };

    public static string UvLevel(double uv) => uv switch
    {
        < 3 => "Low",
        < 6 => "Moderate",
        < 8 => "High",
        < 11 => "Very high",
        _ => "Extreme"
    };

    public static string Day(DateTime date) => date.ToString("dddd", Culture);

    public static string ShortDay(DateTime date) => date.ToString("ddd", Culture);

    public static string LongDate(DateTime date) => date.ToString("dddd d MMMM", Culture);

    public static string ShortDate(DateTime date) => date.ToString("d MMM", Culture);
}
