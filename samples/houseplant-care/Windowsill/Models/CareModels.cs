using System;
using System.Collections.Generic;

namespace Windowsill.Models;

public enum CareTier
{
    ThirstyNow,
    CheckSoil,
    MistOnly,
    RestEasy
}

public enum IndoorLight
{
    Low,
    BrightIndirect,
    SunnySill
}

public enum LastWatered
{
    Today,
    FewDaysAgo,
    AboutAWeek,
    TwoWeeksPlus
}

public enum Season
{
    Winter,
    Spring,
    Summer,
    Autumn
}

public enum SkyKind
{
    Clear,
    PartlyCloudy,
    Overcast,
    Fog,
    Rain,
    Snow,
    Storm
}

public enum AirFeel
{
    Dry,
    Comfortable,
    Humid
}

public enum Necessity
{
    Essential,
    Helpful,
    Optional
}

public enum ReminderKind
{
    Water,
    Mist,
    CheckSoil,
    Rotate,
    Dust,
    Feed,
    Shelter,
    Inspect
}

public sealed record Place(string Name, string Region, string Country, double Latitude, double Longitude)
{
    public string Detail =>
        string.IsNullOrWhiteSpace(Region) || Region == Name
            ? Country
            : string.IsNullOrWhiteSpace(Country) ? Region : $"{Region}, {Country}";
}

public sealed record PlaceList(IReadOnlyList<Place> Items);

public sealed record LocateResult(Place Place, bool Detected);

public sealed record DayWeather(
    DateOnly Date,
    SkyKind Sky,
    double High,
    double Low,
    double Humidity,
    double DaylightHours,
    double SunshineHours);

/// <summary>A week of weather for a place. Days[0] is today at that place.</summary>
public sealed record WeatherReport(
    Place Place,
    double CurrentTemperature,
    SkyKind CurrentSky,
    IReadOnlyList<DayWeather> Days,
    bool IsLive);

public sealed record CareProfile(IndoorLight Light, LastWatered Watered);

public sealed record ChecklistEntry(string Text, Necessity Necessity);

public sealed record TierEditorial(
    IReadOnlyList<string> Headlines,
    IReadOnlyList<ChecklistEntry> Checklist,
    IReadOnlyList<string> SoilNotes,
    IReadOnlyList<string> DayNotes);

/// <summary>One visit's shuffle of the curated pools.</summary>
public sealed record EditorialDeck(
    IReadOnlyDictionary<CareTier, TierEditorial> Tiers,
    IReadOnlyList<string> Tips,
    IReadOnlyDictionary<Season, IReadOnlyList<string>> SeasonTips);

public sealed record DayPlan(
    DayWeather Weather,
    CareTier Tier,
    int MoistureLevel,
    AirFeel Air,
    string Note,
    string LightLine,
    bool IsToday);

public sealed record CareReminder(ReminderKind Kind, string Title, string When, string Note, int DayIndex);

public sealed record SeasonalAlert(bool IsSwing, string Title, string Body);

/// <summary>Everything the page shows, derived from weather, profile and the editorial deck.</summary>
public sealed record CareBriefing(
    Place Place,
    bool IsLive,
    Season Season,
    string SeasonLabel,
    CareTier Tier,
    int MoistureLevel,
    double Droop,
    string SoilSummary,
    SkyKind Sky,
    string SkySummary,
    string DaylightSummary,
    string AirSummary,
    string WhyLine,
    IReadOnlyList<string> Headlines,
    IReadOnlyList<ChecklistEntry> Checklist,
    IReadOnlyList<string> SoilNotes,
    string HeroTip,
    string WeekTip,
    IReadOnlyList<DayPlan> Week,
    IReadOnlyList<CareReminder> Reminders,
    SeasonalAlert Alert);
