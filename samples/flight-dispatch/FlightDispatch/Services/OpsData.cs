using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using FlightDispatch.Models;
using FlightDispatch.ViewModels;

namespace FlightDispatch.Services;

/// <summary>
/// Sample operations data for a fictional carrier at a single hub. Everything is generated in
/// code so the app runs as static files, and all times are relative to the current UTC time so
/// the board always looks live.
/// </summary>
public static class OpsData
{
    public const string Hub = "DEN";

    public static DateTime RoundToFive(DateTime utc)
    {
        var minutes = utc.Minute - (utc.Minute % 5);
        return new DateTime(utc.Year, utc.Month, utc.Day, utc.Hour, minutes, 0, DateTimeKind.Utc);
    }

    public static List<FlightViewModel> CreateFlights(
        DateTime nowUtc,
        Action<FlightViewModel> select,
        Action<FlightViewModel> openActions)
    {
        var t = RoundToFive(nowUtc);

        FlightViewModel F(string number, string tail, string aircraft, string dest, string gate, int inMinutes,
            int delay = 0, bool boarding = false, bool cancelled = false, int pax = 150, int connections = 20,
            int crewMargin = 90)
            => new(number, tail, aircraft, Hub, dest, gate, t.AddMinutes(inMinutes), delay, boarding, cancelled,
                pax, connections, crewMargin, select, openActions);

        var flights = new List<FlightViewModel>
        {
            F("MER 204", "N418MR", "A320neo", "SEA", "B14", 10, boarding: true, pax: 172, connections: 31, crewMargin: 140),
            F("MER 317", "N702MR", "737-800", "ORD", "B22", 20, delay: 35, pax: 164, connections: 46, crewMargin: 55),
            F("MER 118", "N233MR", "A321neo", "JFK", "A07", 35, boarding: true, pax: 208, connections: 58, crewMargin: 110),
            F("MER 452", "N561MR", "E175", "ABQ", "C03", 45, pax: 71, connections: 12, crewMargin: 185),
            F("MER 629", "N910MR", "737 MAX 8", "LAX", "B09", 50, delay: 20, pax: 169, connections: 27, crewMargin: 75),
            F("MER 075", "N127MR", "A320neo", "PHX", "A12", 60, cancelled: true, pax: 158, connections: 22, crewMargin: 0),
            F("MER 880", "N345MR", "787-9", "LHR", "A31", 75, pax: 276, connections: 94, crewMargin: 130),
            F("MER 533", "N608MR", "E175", "BOI", "C11", 85, pax: 68, connections: 9, crewMargin: 60),
            F("MER 266", "N774MR", "A321neo", "MIA", "B17", 95, pax: 196, connections: 41, crewMargin: 160),
            F("MER 941", "N852MR", "737-800", "MSP", "B04", 110, delay: 15, pax: 151, connections: 18, crewMargin: 95),
            F("MER 390", "N199MR", "A320neo", "SFO", "A18", 125, pax: 166, connections: 35, crewMargin: 150),
            F("MER 712", "N466MR", "E175", "SLC", "C07", 140, pax: 64, connections: 7, crewMargin: 200)
        };

        flights[1].DelayReason = "Late inbound";
        flights[4].DelayReason = "Crew";
        flights[9].DelayReason = "ATC flow";

        // One flight starts on hold so the accent colour has something to say.
        flights[7].IsHeld = true;
        flights[7].DelayReason = "Maintenance";

        return flights;
    }

    public static List<WatchItemViewModel> CreateWatchlist(IReadOnlyList<FlightViewModel> flights)
    {
        WatchItemViewModel W(int index, double[] trend, string caption, string phase, string altitude, string speed, string note)
            => new(flights[index], trend, caption, phase, altitude, speed, note);

        return
        [
            W(1, [4, 6, 9, 14, 18, 22, 27, 31, 33, 35], "Inbound ETA drift, min", "Inbound descending", "FL180 ↓", "312 kt",
                "Aircraft arrives from SLC 31 min late. Turn compressed to 34 min."),
            W(7, [2, 2, 3, 3, 5, 8, 8, 9, 12, 12], "Open MEL items, min to clear", "At gate, engineering check", "GND", "0 kt",
                "Hydraulic quantity check in progress. Engineering sign-off pending."),
            W(6, [9, 8, 8, 7, 6, 6, 5, 4, 4, 3], "Load control variance, %", "At gate, fuelling", "GND", "0 kt",
                "Long-haul uplift 61.2 t. Slot at LHR confirmed."),
            W(4, [1, 3, 2, 6, 9, 11, 14, 17, 19, 20], "Crew check-in delay, min", "Inbound en route", "FL360", "447 kt",
                "First officer connecting from ORD. Duty margin 75 min."),
            W(0, [6, 5, 5, 4, 4, 3, 2, 2, 1, 0], "Boarding variance, min", "At gate, boarding", "GND", "0 kt",
                "Boarding 68% complete. Pushback crew assigned.")
        ];
    }

    public static IReadOnlyList<FleetItemViewModel> CreateFleet() =>
    [
        new(0, "A320neo", 22, 24, 0.92, "11.4 h/day", 0),
        new(1, "A321neo", 14, 16, 0.88, "12.1 h/day", 0),
        new(2, "737-800", 17, 21, 0.81, "9.8 h/day", 1),
        new(3, "737 MAX 8", 9, 12, 0.75, "10.6 h/day", 0),
        new(4, "787-9", 6, 6, 0.96, "14.2 h/day", 0),
        new(5, "E175", 18, 26, 0.69, "7.9 h/day", 2)
    ];

    public static IReadOnlyList<DelayCause> CreateDelayCauses()
    {
        (string Code, string Label, double Minutes, string Detail)[] raw =
        [
            ("WX", "Weather", 412, "De-icing queue and low ceilings"),
            ("CRW", "Crew", 268, "Late check-in and duty limits"),
            ("MX", "Maintenance", 231, "Unscheduled line checks"),
            ("ATC", "ATC flow", 187, "Ground delay programmes"),
            ("INB", "Late inbound", 164, "Rotation knock-on"),
            ("GND", "Ground handling", 96, "Bags, catering, fuel")
        ];

        // Tints of the single delay colour, strongest for the biggest cause.
        string[] tints = ["#B83A2E", "#C55D54", "#D07D75", "#DC9D97", "#E5B8B4", "#EED0CD"];

        var total = raw.Sum(r => r.Minutes);
        return raw
            .Select((r, i) => new DelayCause(r.Code, r.Label, r.Minutes, $"{r.Minutes / total * 100:0}%", r.Detail,
                new ImmutableSolidColorBrush(Color.Parse(tints[i]))))
            .ToList();
    }

    public static IReadOnlyList<Bulletin> CreateBulletins(DateTime nowUtc)
    {
        string At(int minutesAgo) => nowUtc.AddMinutes(-minutesAgo).ToString("HH:mm") + "Z";

        return
        [
            new("Weather", "De-icing in effect, pads 1 to 4", "Expect 12 to 18 min added taxi-out for all departures until further notice.", At(4), true, false),
            new("Maintenance", "N608MR hydraulic check", "Engineering on stand C11. Release decision due before " + nowUtc.AddMinutes(40).ToString("HH:mm") + "Z.", At(9), false, true),
            new("ATC", "ORD ground delay programme", "Arrival rate cut to 64 per hour. Average assigned delay 35 min.", At(16), true, false),
            new("Gates", "B22 jet bridge back in service", "Swap for MER 317 no longer required. Tow cancelled.", At(23), false, false),
            new("Crew", "Reserve crew called for MER 629", "Captain positioned. First officer inbound, duty margin 75 min.", At(31), false, true),
            new("Weather", "SIGMET: moderate turbulence FL280 to FL360", "Front Range, valid for the next three hours. Brief crews departing westbound.", At(47), false, false),
            new("Gates", "Concourse C power cart shortage", "Two units out. Prioritise E175 turns under 40 min.", At(58), false, false),
            new("ATC", "Runway 16R/34L closed for inspection", "Planned 20 min closure at the top of the hour. No slot impact expected.", At(72), false, false)
        ];
    }

    public static IReadOnlyList<TimeframeData> CreateTimeframes(DateTime nowUtc)
    {
        var t = RoundToFive(nowUtc);
        return
        [
            Build("6H", "Last 6 hours, 30-minute buckets", 12, i => t.AddMinutes(-30 * (11 - i)).ToString("HH:mm"), 42, 5.5, 14, 11),
            Build("12H", "Last 12 hours, hourly", 12, i => t.AddHours(-(11 - i)).ToString("HH") + ":00", 43, 6.5, 29, 23),
            Build("24H", "Last 24 hours, 2-hour buckets", 12, i => t.AddHours(-2 * (11 - i)).ToString("HH") + ":00", 44, 7.5, 57, 37),
            Build("7D", "Last 7 days, daily average", 7, i => t.AddDays(-(6 - i)).ToString("ddd dd"), 43, 4.5, 318, 51)
        ];
    }

    private static TimeframeData Build(string key, string caption, int count, Func<int, string> label, double centre,
        double swing, int turnsPerBucket, int seed)
    {
        const double target = 42;
        var random = new Random(seed);
        var actual = new List<ChartPoint>(count);
        var targets = new List<ChartPoint>(count);
        var totalTurns = 0;

        for (var i = 0; i < count; i++)
        {
            var wave = Math.Sin(i * 0.85 + seed) * swing;
            var noise = (random.NextDouble() - 0.5) * swing * 0.9;
            var value = Math.Round(centre + wave + noise, 1);
            var turns = turnsPerBucket + random.Next(-turnsPerBucket / 5, turnsPerBucket / 5 + 1);
            totalTurns += turns;
            var text = label(i);
            var delta = value - target;
            var versus = delta >= 0 ? $"+{delta:0.0}" : $"{delta:0.0}";

            actual.Add(new ChartPoint
            {
                Label = text,
                Value = value,
                TooltipText = $"{text}Z  ·  {value:0.0} min avg\n{turns} turns  ·  {versus} vs target"
            });
            targets.Add(new ChartPoint { Label = text, Value = target, TooltipText = $"Target {target:0} min" });
        }

        return new TimeframeData(
            key,
            caption,
            actual,
            targets,
            $"{actual.Average(p => p.Value):0.0}",
            $"{actual.Min(p => p.Value):0.0}",
            $"{actual.Max(p => p.Value):0.0}",
            totalTurns.ToString("N0"));
    }
}
