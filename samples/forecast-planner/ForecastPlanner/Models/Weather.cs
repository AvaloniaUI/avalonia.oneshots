using System;
using System.Collections.Generic;

namespace ForecastPlanner.Models;

public enum WeatherCondition
{
    Clear,
    PartlyCloudy,
    Cloudy,
    Fog,
    Drizzle,
    Rain,
    Thunderstorm,
    Snow
}

public enum Climate
{
    Tropical,
    Arid,
    Mediterranean,
    Oceanic,
    Temperate,
    Continental,
    Subarctic,
    Subtropical
}

public sealed record City(
    string Name,
    string Region,
    string Country,
    double Latitude,
    double Longitude,
    double UtcOffset,
    Climate Climate)
{
    public string Id => Name + "|" + Country;

    public string Subtitle => string.IsNullOrEmpty(Region) ? Country : Region + ", " + Country;

    public string DisplayName => Name + ", " + Country;

    public override string ToString() => Name;
}

public sealed class HourForecast
{
    public DateTime Time { get; init; }
    public double TempC { get; init; }
    public double FeelsC { get; init; }
    public int PrecipChance { get; init; }
    public double PrecipMm { get; init; }
    public double WindKph { get; init; }
    public double GustKph { get; init; }
    public int WindDirection { get; init; }
    public int Humidity { get; init; }
    public double CloudCover { get; init; }
    public double Uv { get; init; }
    public double PressureHpa { get; init; }
    public double VisibilityKm { get; init; }
    public WeatherCondition Condition { get; init; }
    public bool IsNight { get; init; }
}

public sealed class DayForecast
{
    public DateTime Date { get; init; }
    public double HighC { get; init; }
    public double LowC { get; init; }
    public int PrecipChance { get; init; }
    public double PrecipMm { get; init; }
    public double WindKph { get; init; }
    public double UvMax { get; init; }
    public int Humidity { get; init; }
    public DateTime Sunrise { get; init; }
    public DateTime Sunset { get; init; }
    public WeatherCondition Condition { get; init; }
    public required IReadOnlyList<HourForecast> Hours { get; init; }
}

public sealed class Forecast
{
    public required City City { get; init; }
    public DateTime LocalNow { get; init; }
    public required IReadOnlyList<DayForecast> Days { get; init; }

    public DayForecast Today => Days[0];

    public HourForecast Current => Days[0].Hours[LocalNow.Hour];

    /// <summary>Hours starting at the current local hour, running across day boundaries.</summary>
    public List<HourForecast> Upcoming(int count)
    {
        var result = new List<HourForecast>(count);
        var hour = LocalNow.Hour;
        for (var day = 0; day < Days.Count && result.Count < count; day++)
        {
            for (; hour < 24 && result.Count < count; hour++)
                result.Add(Days[day].Hours[hour]);
            hour = 0;
        }

        return result;
    }
}
