using System;
using System.Collections.Generic;
using ForecastPlanner.Models;

namespace ForecastPlanner.Services;

/// <summary>
/// Produces a plausible, fully deterministic forecast for a city. The sample is hosted as static files,
/// so the weather is simulated from the city's climate, latitude and the calendar instead of fetched.
/// The same city and date always give the same weather, so a forecast stays consistent between visits.
/// </summary>
public static class ForecastGenerator
{
    public const int DayCount = 10;

    private static readonly DateTime Epoch = new(2020, 1, 1);

    private readonly record struct Profile(double Mean, double SeasonSwing, double DaySwing, double Wetness, double Wind);

    private static Profile ProfileFor(Climate climate) => climate switch
    {
        Climate.Tropical => new(27, 1.5, 7, 0.55, 12),
        Climate.Arid => new(26, 9, 13, 0.06, 14),
        Climate.Mediterranean => new(18, 7.5, 8, 0.28, 13),
        Climate.Oceanic => new(11.5, 6.5, 6, 0.50, 19),
        Climate.Temperate => new(13, 10, 8, 0.40, 14),
        Climate.Continental => new(7, 14, 9, 0.38, 14),
        Climate.Subarctic => new(3, 12, 6, 0.42, 18),
        _ => new(21, 7, 8, 0.42, 13)
    };

    public static Forecast Create(City city, DateTime utcNow)
    {
        var localNow = utcNow.AddHours(city.UtcOffset);
        var start = localNow.Date;
        var seed = StableHash(city.Id);
        var profile = ProfileFor(city.Climate);
        var days = new List<DayForecast>(DayCount);

        for (var d = 0; d < DayCount; d++)
            days.Add(BuildDay(city, profile, seed, start.AddDays(d)));

        return new Forecast { City = city, LocalNow = localNow, Days = days };
    }

    private static DayForecast BuildDay(City city, Profile profile, int seed, DateTime date)
    {
        var dayNumber = (date - Epoch).TotalDays;
        var dayOfYear = date.DayOfYear;

        // +1 at the height of summer, -1 in midwinter, flipped south of the equator.
        var season = Math.Cos(2 * Math.PI * (dayOfYear - 200) / 365.0);
        if (city.Latitude < 0)
            season = -season;

        var wetness = city.Climate switch
        {
            Climate.Mediterranean => profile.Wetness * (1 - 0.6 * season),
            Climate.Tropical => profile.Wetness * (1 + 0.35 * season),
            _ => profile.Wetness
        };
        var threshold = 1 - wetness * 0.85;

        var (sunrise, sunset) = SunTimes(city, dayOfYear);
        var declination = -23.44 * Math.Cos(2 * Math.PI * (dayOfYear + 10) / 365.0);
        var noonElevation = Math.Max(0, 90 - Math.Abs(city.Latitude - declination));
        var clearSkyUv = 10.5 * Math.Pow(Math.Sin(noonElevation * Math.PI / 180), 1.6);

        var hours = new List<HourForecast>(24);
        for (var h = 0; h < 24; h++)
        {
            var t = dayNumber + h / 24.0;
            var front = Smooth(seed + 11, t / 1.7);
            var ripple = Smooth(seed + 23, t * 24 / 5.0);
            var wetIndex = front * 0.75 + ripple * 0.25;

            var rain = Clamp01((wetIndex - threshold + 0.22) / 0.34);
            var cloud = Clamp01((wetIndex - (threshold - 0.55)) / 0.6);

            var baseTemp = profile.Mean + profile.SeasonSwing * season + (Smooth(seed + 5, t / 3.0) - 0.5) * 8;
            var swing = profile.DaySwing * (1 - 0.45 * cloud);
            var temp = baseTemp
                       + swing / 2 * Math.Cos(2 * Math.PI * (h - 15) / 24.0)
                       + (Smooth(seed + 31, t * 24 / 3.0) - 0.5) * 1.2;

            var wind = profile.Wind * (0.55 + 0.9 * Smooth(seed + 59, t * 24 / 7.0)) + rain * 8;
            var humidity = Math.Clamp(38 + 45 * cloud + 12 * rain - (temp - baseTemp) * 1.5, 15, 100);
            var mid = h + 0.5;
            var isNight = mid < sunrise || mid >= sunset;

            var thunder = rain > 0.6 && temp > 17 && Smooth(seed + 47, t * 24 / 4.0) > 0.72;
            WeatherCondition condition;
            if (rain >= 0.5)
            {
                if (temp <= 0.8)
                    condition = WeatherCondition.Snow;
                else if (thunder)
                    condition = WeatherCondition.Thunderstorm;
                else
                    condition = rain >= 0.72 ? WeatherCondition.Rain : WeatherCondition.Drizzle;
            }
            else if (humidity > 86 && wind < 10 && (h < 9 || h > 21) && cloud > 0.45)
                condition = WeatherCondition.Fog;
            else if (cloud > 0.7)
                condition = WeatherCondition.Cloudy;
            else if (cloud > 0.35)
                condition = WeatherCondition.PartlyCloudy;
            else
                condition = WeatherCondition.Clear;

            var wet = rain >= 0.5;
            var mm = wet
                ? (rain - 0.4) * (condition == WeatherCondition.Snow ? 1.2 : 3.2) * (thunder ? 2.5 : 1)
                : 0;

            var sunFactor = isNight || sunset <= sunrise
                ? 0
                : Math.Max(0, Math.Sin(Math.PI * (mid - sunrise) / (sunset - sunrise)));

            var visibility = condition switch
            {
                WeatherCondition.Fog => 0.6,
                WeatherCondition.Snow => 3,
                WeatherCondition.Rain or WeatherCondition.Thunderstorm => 5,
                WeatherCondition.Drizzle => 9,
                _ => Math.Min(30, 10 + (100 - humidity) * 0.3)
            };

            hours.Add(new HourForecast
            {
                Time = date.AddHours(h),
                TempC = temp,
                FeelsC = FeelsLike(temp, wind, humidity),
                PrecipChance = (int)Math.Round(rain * 100 / 5.0) * 5,
                PrecipMm = Math.Round(mm, 1),
                WindKph = wind,
                GustKph = wind * 1.45 + 3,
                WindDirection = (int)(Smooth(seed + 61, t / 1.3) * 360) % 360,
                Humidity = (int)Math.Round(humidity),
                CloudCover = cloud,
                Uv = clearSkyUv * sunFactor * (1 - 0.7 * cloud),
                PressureHpa = 1013 + (0.5 - front) * 24,
                VisibilityKm = visibility,
                Condition = condition,
                IsNight = isNight
            });
        }

        double high = double.MinValue, low = double.MaxValue, mmTotal = 0, windMax = 0, uvMax = 0, humiditySum = 0;
        var chance = 0;
        double dayCloud = 0;
        int daySamples = 0, storm = 0, snow = 0, rainy = 0, showers = 0, fog = 0;
        foreach (var hour in hours)
        {
            high = Math.Max(high, hour.TempC);
            low = Math.Min(low, hour.TempC);
            mmTotal += hour.PrecipMm;
            windMax = Math.Max(windMax, hour.WindKph);
            uvMax = Math.Max(uvMax, hour.Uv);
            humiditySum += hour.Humidity;
            chance = Math.Max(chance, hour.PrecipChance);

            if (hour.Time.Hour is < 7 or > 20)
                continue;

            dayCloud += hour.CloudCover;
            daySamples++;
            switch (hour.Condition)
            {
                case WeatherCondition.Thunderstorm: storm++; break;
                case WeatherCondition.Snow: snow++; break;
                case WeatherCondition.Rain: rainy++; break;
                case WeatherCondition.Drizzle: showers++; break;
                case WeatherCondition.Fog: fog++; break;
            }
        }

        dayCloud /= Math.Max(1, daySamples);
        WeatherCondition overall;
        if (storm >= 2) overall = WeatherCondition.Thunderstorm;
        else if (snow >= 3) overall = WeatherCondition.Snow;
        else if (rainy >= 3) overall = WeatherCondition.Rain;
        else if (rainy + showers >= 3) overall = WeatherCondition.Drizzle;
        else if (fog >= 4) overall = WeatherCondition.Fog;
        else if (dayCloud > 0.7) overall = WeatherCondition.Cloudy;
        else if (dayCloud > 0.35) overall = WeatherCondition.PartlyCloudy;
        else overall = WeatherCondition.Clear;

        return new DayForecast
        {
            Date = date,
            HighC = high,
            LowC = low,
            PrecipChance = chance,
            PrecipMm = Math.Round(mmTotal, 1),
            WindKph = windMax,
            UvMax = uvMax,
            Humidity = (int)Math.Round(humiditySum / 24),
            Sunrise = date.AddHours(sunrise),
            Sunset = date.AddHours(sunset),
            Condition = overall,
            Hours = hours
        };
    }

    /// <summary>Local clock hours of sunrise and sunset. Both are 12 during polar night.</summary>
    private static (double Sunrise, double Sunset) SunTimes(City city, int dayOfYear)
    {
        var declination = -23.44 * Math.Cos(2 * Math.PI * (dayOfYear + 10) / 365.0) * Math.PI / 180;
        var latitude = city.Latitude * Math.PI / 180;
        var cosHourAngle = Math.Clamp(-Math.Tan(latitude) * Math.Tan(declination), -1, 1);
        var dayLength = 2 * Math.Acos(cosHourAngle) * 180 / Math.PI / 15;
        dayLength = Math.Min(dayLength, 23.98);

        // Solar noon drifts from 12:00 by the distance between the city and its time zone meridian.
        var noon = Math.Clamp(12 + (city.UtcOffset * 15 - city.Longitude) / 15, 10.5, 13.8);
        return (Math.Max(0, noon - dayLength / 2), Math.Min(23.99, noon + dayLength / 2));
    }

    private static double FeelsLike(double temp, double wind, double humidity)
    {
        if (temp <= 10 && wind > 4.8)
        {
            var v = Math.Pow(wind, 0.16);
            return 13.12 + 0.6215 * temp - 11.37 * v + 0.3965 * temp * v;
        }

        if (temp >= 26)
            return temp + (humidity - 40) * 0.08;

        return temp - wind * 0.03;
    }

    private static double Clamp01(double value) => Math.Clamp(value, 0, 1);

    /// <summary>FNV-1a. <c>string.GetHashCode</c> is randomised per process, so it cannot seed the forecast.</summary>
    private static int StableHash(string text)
    {
        unchecked
        {
            var hash = 2166136261;
            foreach (var c in text)
            {
                hash ^= c;
                hash *= 16777619;
            }

            return (int)hash;
        }
    }

    private static double Hash01(int seed, int x)
    {
        unchecked
        {
            var h = (uint)seed * 374761393u + (uint)x * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return h / 4294967296.0;
        }
    }

    /// <summary>Value noise: random values at whole numbers, eased between them.</summary>
    private static double Smooth(int seed, double x)
    {
        var whole = (int)Math.Floor(x);
        var f = x - whole;
        f = f * f * (3 - 2 * f);
        return Hash01(seed, whole) * (1 - f) + Hash01(seed, whole + 1) * f;
    }
}
