using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Windowsill.Models;

namespace Windowsill.Services;

/// <summary>
/// Pure functions that turn weather, indoor light, season and recent care into a care briefing.
/// The numbers stay in here; the page only ever shows tiers, words and pictures.
/// </summary>
public static class CareEngine
{
    private const double ThirstyAt = 6.0;
    private const double CheckAt = 3.6;

    public static CareBriefing Compose(WeatherReport report, CareProfile profile, EditorialDeck deck)
    {
        var days = report.Days;
        var today = days[0];
        var latitude = report.Place.Latitude;
        var season = SeasonFor(today.Date, latitude);
        var tropical = Math.Abs(latitude) < 12;

        // Thirst builds up day by day since the last watering.
        var score = DaysSince(profile.Watered) * DailyThirst(today, profile.Light, season, tropical);

        var week = new List<DayPlan>();
        var noteIndex = new Dictionary<CareTier, int>();
        var mistedYesterday = false;
        var checkStreak = 0;

        for (var i = 0; i < days.Count; i++)
        {
            var day = days[i];
            if (i > 0)
                score += DailyThirst(day, profile.Light, season, tropical);

            var air = AirFor(day);
            CareTier tier;
            if (score >= ThirstyAt || (score >= CheckAt && checkStreak >= 2))
                tier = CareTier.ThirstyNow;
            else if (score >= CheckAt)
                tier = CareTier.CheckSoil;
            else if (air == AirFeel.Dry && !mistedYesterday && score >= 0.8)
                tier = CareTier.MistOnly;
            else
                tier = CareTier.RestEasy;

            var notes = deck.Tiers[tier].DayNotes;
            var n = noteIndex.GetValueOrDefault(tier);
            noteIndex[tier] = n + 1;

            week.Add(new DayPlan(
                day,
                tier,
                MoistureLevel(score),
                air,
                notes[n % notes.Count],
                $"{LightWords(day)} · {AirWords(air).ToLowerInvariant()}",
                i == 0));

            mistedYesterday = tier == CareTier.MistOnly;
            checkStreak = tier == CareTier.CheckSoil ? checkStreak + 1 : 0;
            if (tier == CareTier.ThirstyNow)
                score = 0; // watered: the cycle starts again
        }

        var todayPlan = week[0];
        var todayScore = DaysSince(profile.Watered) * DailyThirst(today, profile.Light, season, tropical);
        var editorial = deck.Tiers[todayPlan.Tier];
        var alert = AlertFor(days);
        var seasonTips = deck.SeasonTips[season];

        return new CareBriefing(
            report.Place,
            report.IsLive,
            season,
            SeasonLabel(today.Date, latitude, season, tropical),
            todayPlan.Tier,
            todayPlan.MoistureLevel,
            Math.Clamp(todayScore / ThirstyAt, 0, 1),
            SoilWords(todayPlan.MoistureLevel),
            report.CurrentSky,
            $"{Degrees(report.CurrentTemperature)} and {SkyWords(report.CurrentSky)}",
            DaylightWords(today.DaylightHours),
            AirWords(todayPlan.Air),
            $"{LightLabel(profile.Light)} · {SeasonLabel(today.Date, latitude, season, tropical).ToLowerInvariant()} · watered {WateredLabel(profile.Watered).ToLowerInvariant()}",
            editorial.Headlines,
            editorial.Checklist,
            editorial.SoilNotes,
            seasonTips[0],
            deck.Tips[0],
            week,
            RemindersFor(week, season, alert),
            alert.Alert);
    }

    public static Season SeasonFor(DateOnly date, double latitude)
    {
        var north = date.Month switch
        {
            12 or 1 or 2 => Season.Winter,
            >= 3 and <= 5 => Season.Spring,
            >= 6 and <= 8 => Season.Summer,
            _ => Season.Autumn
        };

        if (latitude >= 0)
            return north;

        return north switch
        {
            Season.Winter => Season.Summer,
            Season.Summer => Season.Winter,
            Season.Spring => Season.Autumn,
            _ => Season.Spring
        };
    }

    private static string SeasonLabel(DateOnly date, double latitude, Season season, bool tropical)
    {
        if (tropical)
            return "Tropical warmth";

        // Position of the month inside its three-month season.
        var stage = (date.Month % 3) switch
        {
            0 => "Early",
            1 => "Mid",
            _ => "Late"
        };

        var name = season switch
        {
            Season.Winter => "winter",
            Season.Spring => "spring",
            Season.Summer => "summer",
            _ => "autumn"
        };

        return $"{stage} {name}";
    }

    private static double DaysSince(LastWatered watered) => watered switch
    {
        LastWatered.Today => 0,
        LastWatered.FewDaysAgo => 3,
        LastWatered.AboutAWeek => 7,
        _ => 15
    };

    /// <summary>How much drier the soil gets in one day.</summary>
    private static double DailyThirst(DayWeather day, IndoorLight light, Season season, bool tropical)
    {
        var lightFactor = light switch
        {
            IndoorLight.Low => 0.65,
            IndoorLight.BrightIndirect => 1.0,
            _ => 1.4
        };

        var seasonFactor = tropical
            ? 1.1
            : season switch
            {
                Season.Winter => 0.55,
                Season.Autumn => 0.8,
                Season.Spring => 1.0,
                _ => 1.3
            };

        var air = AirFor(day);
        var weatherFactor = 1
                            + Math.Clamp((day.High - 20) / 25, -0.25, 0.5)
                            + (air == AirFeel.Dry ? 0.12 : air == AirFeel.Humid ? -0.12 : 0)
                            + Math.Clamp((day.SunshineHours - 5) / 24, -0.15, 0.25);

        return lightFactor * seasonFactor * weatherFactor;
    }

    /// <summary>How the air indoors is likely to feel. Cold weather means heating, and heating means dry air.</summary>
    private static AirFeel AirFor(DayWeather day)
    {
        var mean = (day.High + day.Low) / 2;
        if (mean < 12)
            return AirFeel.Dry;
        if (day.Humidity < 42)
            return AirFeel.Dry;
        return day.Humidity > 74 ? AirFeel.Humid : AirFeel.Comfortable;
    }

    /// <summary>Three droplets is freshly watered, none is bone dry.</summary>
    private static int MoistureLevel(double score) => score switch
    {
        < 1.5 => 3,
        < CheckAt => 2,
        < ThirstyAt => 1,
        _ => 0
    };

    private static string SoilWords(int moisture) => moisture switch
    {
        3 => "Soil is damp",
        2 => "Top is drying",
        1 => "Dry an inch down",
        _ => "Dry right through"
    };

    public static string SkyWords(SkyKind sky) => sky switch
    {
        SkyKind.Clear => "clear",
        SkyKind.PartlyCloudy => "partly cloudy",
        SkyKind.Overcast => "overcast",
        SkyKind.Fog => "foggy",
        SkyKind.Rain => "rainy",
        SkyKind.Snow => "snowy",
        _ => "stormy"
    };

    private static string LightWords(DayWeather day) => day.Sky switch
    {
        SkyKind.Clear => "Bright, clear light",
        SkyKind.PartlyCloudy => "Sun between clouds",
        SkyKind.Overcast => "Soft grey light",
        SkyKind.Fog => "Dim, misty light",
        SkyKind.Rain => "Dull, rainy light",
        SkyKind.Snow => "Pale, snowy light",
        _ => "Dark, stormy skies"
    };

    private static string AirWords(AirFeel air) => air switch
    {
        AirFeel.Dry => "Dry indoor air",
        AirFeel.Comfortable => "Comfortable air",
        _ => "Soft, humid air"
    };

    private static string DaylightWords(double hours)
    {
        var whole = (int)Math.Floor(hours);
        var minutes = (int)Math.Round((hours - whole) * 60);
        if (minutes == 60)
        {
            whole++;
            minutes = 0;
        }

        var phrase = hours switch
        {
            < 9 => "Short days",
            < 11 => "Modest daylight",
            < 13 => "Balanced days",
            < 15 => "Long days",
            _ => "Very long days"
        };

        return string.Create(CultureInfo.InvariantCulture, $"{phrase} · {whole}h {minutes:00}m of light");
    }

    /// <summary>A whole-degree temperature, without the "-0" that rounding can produce.</summary>
    public static string Degrees(double value) =>
        ((int)Math.Round(value)).ToString(CultureInfo.InvariantCulture) + "°";

    public static string TierName(CareTier tier) => tier switch
    {
        CareTier.ThirstyNow => "Thirsty Now",
        CareTier.CheckSoil => "Check Soil",
        CareTier.MistOnly => "Mist Only",
        _ => "Rest Easy"
    };

    public static string LightLabel(IndoorLight light) => light switch
    {
        IndoorLight.Low => "Low light",
        IndoorLight.BrightIndirect => "Bright indirect",
        _ => "Sunny sill"
    };

    public static string WateredLabel(LastWatered watered) => watered switch
    {
        LastWatered.Today => "Today",
        LastWatered.FewDaysAgo => "A few days ago",
        LastWatered.AboutAWeek => "About a week ago",
        _ => "Two weeks or more ago"
    };

    public static string DayName(DateOnly date, int index) => index switch
    {
        0 => "Today",
        1 => "Tomorrow",
        _ => date.ToString("dddd", CultureInfo.InvariantCulture)
    };

    /// <summary>A day name for the middle of a sentence: "today", "tomorrow" or "Tuesday".</summary>
    private static string DayInSentence(DateOnly date, int index) => index switch
    {
        0 => "today",
        1 => "tomorrow",
        _ => date.ToString("dddd", CultureInfo.InvariantCulture)
    };

    private static (SeasonalAlert Alert, int DayIndex, bool Colder) AlertFor(IReadOnlyList<DayWeather> days)
    {
        var biggest = 0.0;
        var at = -1;
        for (var i = 1; i < days.Count; i++)
        {
            var high = days[i].High - days[i - 1].High;
            var low = days[i].Low - days[i - 1].Low;
            var change = Math.Abs(high) >= Math.Abs(low) ? high : low;
            if (Math.Abs(change) > Math.Abs(biggest))
            {
                biggest = change;
                at = i;
            }
        }

        if (at > 0 && Math.Abs(biggest) >= 6)
        {
            var day = DayName(days[at].Date, at);
            var before = DayInSentence(days[at - 1].Date, at - 1);
            var after = DayInSentence(days[at].Date, at);
            var when = at == 1 ? "tomorrow" : $"on {day}";
            var degrees = Math.Round(Math.Abs(biggest));

            if (biggest < 0)
            {
                return (new SeasonalAlert(
                    true,
                    $"Cold snap {when}",
                    $"Outdoor temperatures fall about {degrees:0}° between {before} and {after}. "
                    + "Pull pots a hand's width back from the glass, keep leaves off cold panes and hold the watering can until it passes."), at, true);
            }

            return (new SeasonalAlert(
                true,
                $"Warm spell {when}",
                $"Outdoor temperatures jump about {degrees:0}° between {before} and {after}. "
                + "Soil will dry faster than it has all week, so check a day earlier and give sun-facing pots a little shade."), at, false);
        }

        for (var i = 0; i < days.Count; i++)
        {
            if (days[i].Low <= 0)
            {
                var day = DayName(days[i].Date, i);
                return (new SeasonalAlert(
                    true,
                    i == 0 ? "Frost outside tonight" : $"Frost outside {(i == 1 ? "tomorrow" : $"on {day}")}",
                    "Windowsills run colder than the room after dark. Move pots inward before bed and draw the curtain behind them, not over them."), i, true);
            }
        }

        return (new SeasonalAlert(
            false,
            "Steady week ahead",
            "No sudden temperature swings in the forecast. Keep to your usual rhythm and let the plants settle."), -1, false);
    }

    private static IReadOnlyList<CareReminder> RemindersFor(
        IReadOnlyList<DayPlan> week,
        Season season,
        (SeasonalAlert Alert, int DayIndex, bool Colder) alert)
    {
        var reminders = new List<CareReminder>();

        string When(int index) => index switch
        {
            0 => "Today",
            1 => "Tomorrow",
            _ => week[index].Weather.Date.ToString("ddd d MMM", CultureInfo.InvariantCulture)
        };

        int First(CareTier tier)
        {
            for (var i = 0; i < week.Count; i++)
            {
                if (week[i].Tier == tier)
                    return i;
            }

            return -1;
        }

        var water = First(CareTier.ThirstyNow);
        reminders.Add(water >= 0
            ? new CareReminder(ReminderKind.Water, "Deep drink", When(water), "Until it runs from the drainage holes.", water)
            : new CareReminder(ReminderKind.Water, "Deep drink", "Next week", "No watering needed before then.", 99));

        var check = First(CareTier.CheckSoil);
        if (check >= 0)
            reminders.Add(new CareReminder(ReminderKind.CheckSoil, "Finger test", When(check), "Two knuckles deep, every pot.", check));

        var mist = First(CareTier.MistOnly);
        if (mist >= 0)
            reminders.Add(new CareReminder(ReminderKind.Mist, "Morning mist", When(mist), "Fine spray, leaves only.", mist));

        if (alert.Alert.IsSwing && alert.DayIndex >= 0)
        {
            reminders.Add(alert.Colder
                ? new CareReminder(ReminderKind.Shelter, "Back from the glass", When(alert.DayIndex), "Cold panes nip leaves.", alert.DayIndex)
                : new CareReminder(ReminderKind.Shelter, "Shade the sill", When(alert.DayIndex), "A sheer curtain is enough.", alert.DayIndex));
        }

        // Turn the pots on the brightest day in the middle of the week.
        var brightest = 2;
        for (var i = 2; i < week.Count - 1; i++)
        {
            if (week[i].Weather.SunshineHours > week[brightest].Weather.SunshineHours)
                brightest = i;
        }

        reminders.Add(new CareReminder(ReminderKind.Rotate, "Quarter turn", When(brightest), "Even light, even growth.", brightest));

        var weekend = -1;
        for (var i = 1; i < week.Count; i++)
        {
            if (week[i].Weather.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                weekend = i;
                break;
            }
        }

        if (weekend >= 0)
            reminders.Add(new CareReminder(ReminderKind.Dust, "Dust the leaves", When(weekend), "Damp cloth, top and underside.", weekend));

        reminders.Add(season is Season.Spring or Season.Summer
            ? new CareReminder(ReminderKind.Feed, "Feed, half strength", When(week.Count - 2), "Only into damp soil.", week.Count - 2)
            : new CareReminder(ReminderKind.Feed, "Skip the feed", "Until spring", "Resting roots can't use it.", 100));

        reminders.Add(new CareReminder(ReminderKind.Inspect, "Pest patrol", When(week.Count - 1), "Look under leaves and along stems.", week.Count - 1));

        return reminders.OrderBy(r => r.DayIndex).ToList();
    }
}
