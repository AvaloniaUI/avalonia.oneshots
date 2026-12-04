using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Windowsill.Models;

namespace Windowsill.Services;

public interface IWeatherService
{
    /// <summary>Finds roughly where the visitor is. Never throws; falls back to a default city.</summary>
    Task<LocateResult> LocateAsync(CancellationToken ct);

    /// <summary>Searches for cities by name.</summary>
    Task<PlaceList> SearchAsync(string query, CancellationToken ct);

    /// <summary>A week of weather and daylight. Falls back to a typical week when offline.</summary>
    Task<WeatherReport> GetReportAsync(Place place, CancellationToken ct);
}

/// <summary>
/// Weather, daylight and city search from Open-Meteo, location from a public IP lookup.
/// Every endpoint is public, keyless and CORS-enabled, so the same code runs in the browser.
/// </summary>
public sealed class OpenMeteoWeatherService : IWeatherService
{
    public static readonly Place DefaultPlace = new("London", "England", "United Kingdom", 51.5074, -0.1278);

    private static readonly HttpClient Http = new();
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(9);

    public async Task<LocateResult> LocateAsync(CancellationToken ct)
    {
        try
        {
            var dto = await GetAsync("https://get.geojs.io/v1/ip/geo.json", WeatherJsonContext.Default.GeoJsDto, ct);
            if (dto is not null
                && !string.IsNullOrWhiteSpace(dto.City)
                && TryParse(dto.Latitude, out var lat)
                && TryParse(dto.Longitude, out var lon))
            {
                return new LocateResult(new Place(dto.City!, dto.Region ?? "", dto.Country ?? "", lat, lon), true);
            }
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Try the second lookup.
        }

        try
        {
            var dto = await GetAsync(
                "https://ipwho.is/?fields=success,city,region,country,latitude,longitude",
                WeatherJsonContext.Default.IpWhoDto,
                ct);
            if (dto is { Success: true } && !string.IsNullOrWhiteSpace(dto.City))
                return new LocateResult(new Place(dto.City!, dto.Region ?? "", dto.Country ?? "", dto.Latitude, dto.Longitude), true);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Fall through to the default city.
        }

        return new LocateResult(DefaultPlace, false);
    }

    public async Task<PlaceList> SearchAsync(string query, CancellationToken ct)
    {
        var url = "https://geocoding-api.open-meteo.com/v1/search?count=6&language=en&format=json&name="
                  + Uri.EscapeDataString(query.Trim());
        var dto = await GetAsync(url, WeatherJsonContext.Default.GeocodeDto, ct);

        var places = new List<Place>();
        if (dto?.Results is not null)
        {
            foreach (var r in dto.Results)
            {
                if (!string.IsNullOrWhiteSpace(r.Name))
                    places.Add(new Place(r.Name!, r.Admin1 ?? "", r.Country ?? "", r.Latitude, r.Longitude));
            }
        }

        return new PlaceList(places);
    }

    public async Task<WeatherReport> GetReportAsync(Place place, CancellationToken ct)
    {
        try
        {
            var where = string.Create(
                CultureInfo.InvariantCulture,
                $"latitude={place.Latitude:0.####}&longitude={place.Longitude:0.####}");
            var url = "https://api.open-meteo.com/v1/forecast?" + where
                + "&current=temperature_2m,weather_code"
                + "&daily=weather_code,temperature_2m_max,temperature_2m_min,relative_humidity_2m_mean,daylight_duration,sunshine_duration"
                + "&timezone=auto&forecast_days=7";

            var dto = await GetAsync(url, WeatherJsonContext.Default.ForecastDto, ct);
            var report = dto is null ? null : Map(place, dto);
            if (report is not null)
                return report;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Offline or blocked: fall back to a typical week.
        }

        ct.ThrowIfCancellationRequested();
        return TypicalWeek.For(place, DateOnly.FromDateTime(DateTime.Now));
    }

    private static WeatherReport? Map(Place place, ForecastDto dto)
    {
        var daily = dto.Daily;
        if (daily?.Time is null || daily.Time.Count == 0)
            return null;

        var days = new List<DayWeather>();
        for (var i = 0; i < daily.Time.Count; i++)
        {
            if (!DateOnly.TryParseExact(daily.Time[i], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                continue;

            var high = At(daily.High, i, 18);
            var low = At(daily.Low, i, high - 6);
            days.Add(new DayWeather(
                date,
                SkyFromCode((int)At(daily.WeatherCode, i, 3)),
                high,
                low,
                At(daily.Humidity, i, 60),
                At(daily.Daylight, i, 12 * 3600) / 3600d,
                At(daily.Sunshine, i, 5 * 3600) / 3600d));
        }

        if (days.Count == 0)
            return null;

        var currentTemp = dto.Current?.Temperature ?? (days[0].High + days[0].Low) / 2;
        var currentSky = dto.Current is null ? days[0].Sky : SkyFromCode(dto.Current.WeatherCode);
        return new WeatherReport(place, currentTemp, currentSky, days, true);
    }

    private static double At(List<double?>? values, int index, double fallback) =>
        values is not null && index < values.Count && values[index] is { } v ? v : fallback;

    /// <summary>Maps a WMO weather code to the handful of skies the app draws.</summary>
    public static SkyKind SkyFromCode(int code) => code switch
    {
        0 => SkyKind.Clear,
        1 or 2 => SkyKind.PartlyCloudy,
        3 => SkyKind.Overcast,
        45 or 48 => SkyKind.Fog,
        >= 51 and <= 67 => SkyKind.Rain,
        >= 71 and <= 77 => SkyKind.Snow,
        >= 80 and <= 82 => SkyKind.Rain,
        85 or 86 => SkyKind.Snow,
        >= 95 => SkyKind.Storm,
        _ => SkyKind.Overcast
    };

    private static bool TryParse(string? text, out double value) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    private static async Task<T?> GetAsync<T>(
        string url,
        System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> typeInfo,
        CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        return await Http.GetFromJsonAsync(url, typeInfo, timeout.Token);
    }
}

/// <summary>
/// A plausible week for a latitude and date, generated in code.
/// Used when the weather service cannot be reached, and labelled as such in the UI.
/// </summary>
public static class TypicalWeek
{
    public static WeatherReport For(Place place, DateOnly today)
    {
        var days = new List<DayWeather>();
        for (var i = 0; i < 7; i++)
        {
            var date = today.AddDays(i);
            var n = date.DayOfYear;
            var wobble = Math.Sin(n * 1.7) * 2.2 + Math.Sin(n * 0.63) * 1.4;
            var mean = MeanTemperature(place.Latitude, n) + wobble;
            var daylight = DaylightHours(place.Latitude, n);
            var cloud = (Math.Sin(n * 2.3) + 1) / 2;

            var sky = cloud switch
            {
                < 0.25 => SkyKind.Clear,
                < 0.5 => SkyKind.PartlyCloudy,
                < 0.78 => SkyKind.Overcast,
                _ => mean < 0.5 ? SkyKind.Snow : SkyKind.Rain
            };

            days.Add(new DayWeather(
                date,
                sky,
                Math.Round(mean + 3.5, 1),
                Math.Round(mean - 3.5, 1),
                Math.Round(55 + cloud * 35),
                daylight,
                Math.Round(daylight * (1 - cloud) * 0.7, 1)));
        }

        return new WeatherReport(place, Math.Round((days[0].High + days[0].Low) / 2), days[0].Sky, days, false);
    }

    private static double MeanTemperature(double latitude, int dayOfYear)
    {
        var abs = Math.Abs(latitude);
        var annual = 27 - 0.45 * abs;
        var amplitude = Math.Min(abs / 3.2, 14);
        var phase = Math.Cos(2 * Math.PI * (dayOfYear - 200) / 365d);
        return annual + amplitude * (latitude >= 0 ? phase : -phase);
    }

    public static double DaylightHours(double latitude, int dayOfYear)
    {
        var declination = 23.44 * Math.PI / 180 * Math.Sin(2 * Math.PI * (284 + dayOfYear) / 365d);
        var phi = Math.Clamp(latitude, -66, 66) * Math.PI / 180;
        var x = Math.Clamp(-Math.Tan(phi) * Math.Tan(declination), -1, 1);
        return 24 / Math.PI * Math.Acos(x);
    }
}

public sealed class ForecastDto
{
    [JsonPropertyName("current")]
    public CurrentDto? Current { get; set; }

    [JsonPropertyName("daily")]
    public DailyDto? Daily { get; set; }
}

public sealed class CurrentDto
{
    [JsonPropertyName("temperature_2m")]
    public double Temperature { get; set; }

    [JsonPropertyName("weather_code")]
    public int WeatherCode { get; set; }
}

public sealed class DailyDto
{
    [JsonPropertyName("time")]
    public List<string>? Time { get; set; }

    [JsonPropertyName("weather_code")]
    public List<double?>? WeatherCode { get; set; }

    [JsonPropertyName("temperature_2m_max")]
    public List<double?>? High { get; set; }

    [JsonPropertyName("temperature_2m_min")]
    public List<double?>? Low { get; set; }

    [JsonPropertyName("relative_humidity_2m_mean")]
    public List<double?>? Humidity { get; set; }

    [JsonPropertyName("daylight_duration")]
    public List<double?>? Daylight { get; set; }

    [JsonPropertyName("sunshine_duration")]
    public List<double?>? Sunshine { get; set; }
}

public sealed class GeocodeDto
{
    [JsonPropertyName("results")]
    public List<GeocodeResultDto>? Results { get; set; }
}

public sealed class GeocodeResultDto
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("admin1")]
    public string? Admin1 { get; set; }

    [JsonPropertyName("country")]
    public string? Country { get; set; }

    [JsonPropertyName("latitude")]
    public double Latitude { get; set; }

    [JsonPropertyName("longitude")]
    public double Longitude { get; set; }
}

public sealed class GeoJsDto
{
    [JsonPropertyName("city")]
    public string? City { get; set; }

    [JsonPropertyName("region")]
    public string? Region { get; set; }

    [JsonPropertyName("country")]
    public string? Country { get; set; }

    [JsonPropertyName("latitude")]
    public string? Latitude { get; set; }

    [JsonPropertyName("longitude")]
    public string? Longitude { get; set; }
}

public sealed class IpWhoDto
{
    [JsonPropertyName("success")]
    public bool Success { get; set; }

    [JsonPropertyName("city")]
    public string? City { get; set; }

    [JsonPropertyName("region")]
    public string? Region { get; set; }

    [JsonPropertyName("country")]
    public string? Country { get; set; }

    [JsonPropertyName("latitude")]
    public double Latitude { get; set; }

    [JsonPropertyName("longitude")]
    public double Longitude { get; set; }
}

/// <summary>Source-generated JSON metadata, so nothing here needs reflection after trimming.</summary>
[JsonSerializable(typeof(ForecastDto))]
[JsonSerializable(typeof(GeocodeDto))]
[JsonSerializable(typeof(GeoJsDto))]
[JsonSerializable(typeof(IpWhoDto))]
public sealed partial class WeatherJsonContext : JsonSerializerContext
{
}
