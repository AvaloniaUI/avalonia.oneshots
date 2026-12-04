using System;
using System.Collections.Generic;
using System.Linq;
using TrailCrew.Models;

namespace TrailCrew.Services;

/// <summary>The club's starting state. Dates are relative to "now" so the schedule is always current.</summary>
internal static class SeedData
{
    public static ClubData Create(DateTime now)
    {
        var today = now.Date;

        var me = new Member("me", "Jordan Lee", "JL", 0);
        string[] names =
        [
            "Maya Okafor", "Liam Chen", "Sofia Reyes", "Noah Patel", "Priya Nair", "Tom Becker",
            "Aiko Tanaka", "Diego Alvarez", "Hannah Schultz", "Kwame Mensah", "Elena Rossi", "Ben Carter",
        ];
        var members = new List<Member> { me };
        for (var i = 0; i < names.Length; i++)
        {
            var parts = names[i].Split(' ');
            members.Add(new Member($"m{i + 1}", names[i], $"{parts[0][0]}{parts[1][0]}", i % 7 + 1));
        }

        var others = members.Skip(1).ToList();
        var rotation = 0;

        void Fill(Dictionary<string, RsvpStatus> rsvps, int going, int maybe, int declined, RsvpStatus mine)
        {
            var index = rotation;
            rotation += 5;
            for (var k = 0; k < going; k++) rsvps[others[index++ % others.Count].Id] = RsvpStatus.Going;
            for (var k = 0; k < maybe; k++) rsvps[others[index++ % others.Count].Id] = RsvpStatus.Maybe;
            for (var k = 0; k < declined; k++) rsvps[others[index++ % others.Count].Id] = RsvpStatus.Declined;
            if (mine != RsvpStatus.None) rsvps[me.Id] = mine;
        }

        RunSession Run(string id, string title, string location, DateTime start, int minutes, double km, int elevation,
            PaceGroup pace, int capacity, int going, int maybe, RsvpStatus mine = RsvpStatus.None,
            bool hydration = false, bool cancelled = false)
        {
            var run = new RunSession
            {
                Id = id, Title = title, Location = location, Start = start, DurationMinutes = minutes,
                DistanceKm = km, ElevationM = elevation, Pace = pace, Capacity = capacity,
                HasHydration = hydration, Cancelled = cancelled,
            };
            Fill(run.Rsvps, going, maybe, 0, mine);
            return run;
        }

        ClubEvent Event(string id, string title, EventKind kind, string location, string blurb, DateTime start,
            int rsvpDaysBefore, int capacity, int going, int maybe, int declined, RsvpStatus mine = RsvpStatus.None)
        {
            var clubEvent = new ClubEvent
            {
                Id = id, Title = title, Kind = kind, Location = location, Blurb = blurb, Start = start,
                RsvpBy = start.Date.AddDays(-rsvpDaysBefore), Capacity = capacity,
            };
            Fill(clubEvent.Rsvps, going, maybe, declined, mine);
            return clubEvent;
        }

        // Two sessions sit either side of "now" so the live and starting-soon states are always on show.
        var liveStart = Floor5(now.AddMinutes(-25));
        var soonStart = Floor5(now.AddMinutes(45));
        var earlier = now.Hour >= 9 ? today.AddHours(6) : today.AddDays(-1).AddHours(18.5);

        var runs = new List<RunSession>
        {
            Run("r0", "Dawn patrol easy miles", "Canal towpath", earlier, 50, 7, 20, PaceGroup.Easy, 14, 9, 0),
            Run("r1", "Drop-in tempo loops", "Riverside Park track", liveStart, 60, 8, 40, PaceGroup.Steady, 14, 10, 1),
            Run("r2", "Hill repeats", "Signal Hill lower gate", soonStart, 50, 6, 220, PaceGroup.Fast, 12, 7, 3),
            Run("r3", "Sunrise ridge loop", "Eagle Gap car park", today.AddDays(1).AddHours(6.25), 75, 11, 380, PaceGroup.Steady, 10, 10, 1),
            Run("r4", "Track intervals", "Riverside Park track", today.AddDays(1).AddHours(18.5), 60, 7, 10, PaceGroup.Fast, 16, 6, 4),
            Run("r5", "Social 5K and coffee", "Mill Street Roasters", today.AddDays(2).AddHours(18.5), 45, 5, 30, PaceGroup.All, 20, 10, 1, RsvpStatus.Going),
            Run("r6", "Long trail run: Three Peaks", "Pine Hollow trailhead", today.AddDays(3).AddHours(7), 180, 24, 940, PaceGroup.Steady, 16, 9, 2, RsvpStatus.Going, hydration: true),
            Run("r7", "Ridge scramble", "North Quarry gate", today.AddDays(4).AddHours(8), 90, 9, 610, PaceGroup.Steady, 12, 5, 0, cancelled: true),
            Run("r8", "Recovery jog and stretch", "Canal towpath", today.AddDays(5).AddHours(18), 40, 5, 15, PaceGroup.Easy, 14, 4, 2),
            Run("r9", "Long trail run: Quarry Rim", "North Quarry gate", today.AddDays(6).AddHours(7.5), 150, 19, 720, PaceGroup.All, 16, 5, 3, hydration: true),
        };

        var events = new List<ClubEvent>
        {
            Event("e1", "Ridgeline 25K Trail Race", EventKind.Race, "Pine Hollow State Forest",
                "Club wave start, a shared gear drop and tacos at the finish. Bring a cup: the course is cupless.",
                today.AddDays(9).AddHours(7.5), 4, 14, 8, 2, 1, RsvpStatus.Going),
            Event("e2", "Trail work morning", EventKind.TrailDay, "Eagle Gap north switchbacks",
                "Clearing drainage and rebuilding two steps with the parks crew. Gloves and tools provided.",
                today.AddDays(12).AddHours(8), 2, 12, 5, 3, 2),
            Event("e3", "Headlamp night run and chili", EventKind.Social, "Signal Hill hut",
                "An easy 8 km loop under headlamps, then chili at the hut. Places are limited by the hut.",
                today.AddDays(16).AddHours(19), 2, 11, 10, 1, 0),
            Event("e4", "Downhill technique clinic", EventKind.Clinic, "North Quarry descent",
                "Coached session on foot placement and braking for steep, loose descents.",
                today.AddDays(23).AddHours(9), 3, 10, 4, 1, 1),
        };

        var channels = new List<ChatChannel>
        {
            new("general", "general"),
            new("trail-talk", "trail-talk"),
            new("carpool", "carpool"),
        };

        var messageId = 0;
        ChatMessage Message(string channel, int member, int minutesAgo, string text) => new()
        {
            Id = $"s{messageId++}", ChannelId = channel, AuthorId = $"m{member}", Text = text,
            SentAt = now.AddMinutes(-minutesAgo),
        };

        var messages = new List<ChatMessage>
        {
            Message("general", 1, 95, "Morning crew. Three Peaks long run is on this week. Forecast looks cold but dry."),
            Message("general", 2, 88, "In. Is the stream crossing at km 9 passable after the rain?"),
            Message("general", 1, 84, "Scouted it yesterday. Ankle deep, so pack spare socks."),
            Message("general", 3, 51, "I can drive from the east side, two seats free. Details in carpool."),
            new()
            {
                Id = $"s{messageId++}", ChannelId = "general", SentAt = now.AddMinutes(-40),
                SystemKey = "SysRsvp", SystemArgs = ["Noah", "Long trail run: Three Peaks"],
            },
            Message("general", 5, 22, "Reminder: the hydration stations still need volunteers. Check the Duty tab."),
            Message("general", 6, 9, "Hill repeats tonight. Who is pacing the fast group?"),
            Message("trail-talk", 7, 300, "Eagle Gap north switchbacks are icy before 8. Microspikes recommended."),
            Message("trail-talk", 8, 240, "Pine Hollow loop is clear, one fallen tree near the second junction."),
            Message("trail-talk", 9, 60, "Logged Quarry Rim for the challenge. That last climb is brutal."),
            Message("carpool", 3, 50, "Leaving Mill Street at 6:15 on long run day. Two seats."),
            Message("carpool", 10, 35, "I will take one, thanks Sofia."),
            Message("carpool", 11, 12, "Anyone heading out from the university side?"),
        };

        // Volunteer rotation: members with the fewest shifts this season are assigned first.
        var shifts = new Dictionary<string, int>
        {
            ["me"] = 1, ["m1"] = 4, ["m2"] = 2, ["m3"] = 3, ["m4"] = 1, ["m5"] = 5, ["m6"] = 3,
            ["m7"] = 2, ["m8"] = 4, ["m9"] = 2, ["m10"] = 3, ["m11"] = 1, ["m12"] = 2,
        };
        var order = members.OrderBy(m => shifts[m.Id]).ThenBy(m => m.Name).Select(m => m.Id).ToList();
        var next = 0;
        var slotId = 0;

        (DutyRole Role, string Station)[] posts =
        [
            (DutyRole.Hydration, "km 6"), (DutyRole.Hydration, "km 14"), (DutyRole.Marshal, "km 9"),
            (DutyRole.Sweeper, ""), (DutyRole.LeadPacer, ""),
        ];

        List<DutySlot> Day(int daysAhead, string title, DutyStatus?[] statuses)
        {
            var slots = new List<DutySlot>();
            for (var i = 0; i < posts.Length; i++)
            {
                var status = statuses[i];
                slots.Add(new DutySlot
                {
                    Id = $"d{slotId++}", Date = today.AddDays(daysAhead), RunTitle = title,
                    Role = posts[i].Role, Station = posts[i].Station,
                    MemberId = status is null ? null : order[next++ % order.Count],
                    Status = status ?? DutyStatus.Open,
                });
            }

            return slots;
        }

        var duty = new List<DutySlot>();
        duty.AddRange(Day(3, "Long trail run: Three Peaks",
            [DutyStatus.Confirmed, DutyStatus.Pending, DutyStatus.Confirmed, DutyStatus.Confirmed, DutyStatus.Pending]));
        duty.AddRange(Day(6, "Long trail run: Quarry Rim",
            [DutyStatus.Confirmed, DutyStatus.Pending, DutyStatus.SwapRequested, DutyStatus.Pending, null]));
        duty.AddRange(Day(13, "Long trail run: Canal to Crest",
            [DutyStatus.Pending, null, DutyStatus.Pending, null, DutyStatus.Pending]));

        var trails = new List<TrailSegment>
        {
            new() { Id = "t1", Name = "Quarry Rim", DistanceKm = 7.4, ElevationM = 310, Difficulty = TrailDifficulty.Steep, Logged = true },
            new() { Id = "t2", Name = "Pine Hollow loop", DistanceKm = 11.2, ElevationM = 420, Difficulty = TrailDifficulty.Rolling, Logged = true },
            new() { Id = "t3", Name = "Eagle Gap north", DistanceKm = 9.8, ElevationM = 560, Difficulty = TrailDifficulty.Steep },
            new() { Id = "t4", Name = "Three Peaks traverse", DistanceKm = 24, ElevationM = 940, Difficulty = TrailDifficulty.Technical },
            new() { Id = "t5", Name = "Signal Hill ladder", DistanceKm = 5.6, ElevationM = 380, Difficulty = TrailDifficulty.Steep },
            new() { Id = "t6", Name = "Canal to Crest", DistanceKm = 14.5, ElevationM = 610, Difficulty = TrailDifficulty.Rolling },
        };

        var km = new Dictionary<string, double>
        {
            ["me"] = 28.5, ["m1"] = 41.2, ["m2"] = 38.0, ["m3"] = 26.1, ["m4"] = 17.5, ["m5"] = 22.3, ["m6"] = 21.0,
            ["m7"] = 35.6, ["m8"] = 31.9, ["m9"] = 30.4, ["m10"] = 24.8, ["m11"] = 13.2, ["m12"] = 10.5,
        };

        return new ClubData
        {
            Me = me, Members = members, Runs = runs, Events = events, Channels = channels, Messages = messages,
            Duty = duty, Trails = trails, Km = km, Shifts = shifts, ChallengeName = "Ridgeline 500",
            GoalKm = 500, SeasonEnd = today.AddDays(23), Online = 7,
        };
    }

    private static DateTime Floor5(DateTime value) =>
        new(value.Year, value.Month, value.Day, value.Hour, value.Minute / 5 * 5, 0);
}
