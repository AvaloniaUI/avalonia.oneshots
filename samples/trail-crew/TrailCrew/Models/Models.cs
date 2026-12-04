using System;
using System.Collections.Generic;

namespace TrailCrew.Models;

public enum RsvpStatus { None, Going, Maybe, Declined }

public enum PaceGroup { Easy, Steady, Fast, All }

public enum EventKind { Race, TrailDay, Social, Clinic }

public enum DutyRole { Hydration, Marshal, Sweeper, LeadPacer }

public enum DutyStatus { Open, Pending, Confirmed, SwapRequested }

public enum TrailDifficulty { Rolling, Steep, Technical }

public sealed record Member(string Id, string Name, string Initials, int ColorIndex);

/// <summary>A session on the weekly run schedule.</summary>
public sealed class RunSession
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Location { get; init; } = "";
    public DateTime Start { get; init; }
    public int DurationMinutes { get; init; }
    public double DistanceKm { get; init; }
    public int ElevationM { get; init; }
    public PaceGroup Pace { get; init; }
    public int Capacity { get; init; }
    public bool HasHydration { get; init; }
    public bool Cancelled { get; init; }
    public Dictionary<string, RsvpStatus> Rsvps { get; } = new();

    public DateTime End => Start.AddMinutes(DurationMinutes);
}

/// <summary>A one-off club event with tracked RSVPs.</summary>
public sealed class ClubEvent
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public EventKind Kind { get; init; }
    public string Location { get; init; } = "";
    public string Blurb { get; init; } = "";
    public DateTime Start { get; init; }
    public DateTime RsvpBy { get; init; }
    public int Capacity { get; init; }
    public Dictionary<string, RsvpStatus> Rsvps { get; } = new();
}

public sealed record ChatChannel(string Id, string Name);

public sealed class ChatMessage
{
    public string Id { get; init; } = "";
    public string ChannelId { get; init; } = "";

    /// <summary>Null for system messages.</summary>
    public string? AuthorId { get; init; }
    public string Text { get; init; } = "";
    public DateTime SentAt { get; init; }

    /// <summary>True while the write has not been acknowledged by the cloud.</summary>
    public bool Pending { get; set; }

    /// <summary>For system messages: a localisation key and its arguments ("@Key" arguments are localised too).</summary>
    public string? SystemKey { get; init; }
    public string[] SystemArgs { get; init; } = [];
}

/// <summary>One volunteer position on a long-run day.</summary>
public sealed class DutySlot
{
    public string Id { get; init; } = "";
    public DateTime Date { get; init; }
    public string RunTitle { get; init; } = "";
    public DutyRole Role { get; init; }
    public string Station { get; init; } = "";
    public string? MemberId { get; set; }
    public DutyStatus Status { get; set; }
}

public sealed class TrailSegment
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public double DistanceKm { get; init; }
    public int ElevationM { get; init; }
    public TrailDifficulty Difficulty { get; init; }
    public bool Logged { get; set; }
}

/// <summary>The club's shared state as held in the cloud database.</summary>
public sealed class ClubData
{
    public Member Me { get; init; } = null!;
    public List<Member> Members { get; init; } = [];
    public List<RunSession> Runs { get; init; } = [];
    public List<ClubEvent> Events { get; init; } = [];
    public List<ChatChannel> Channels { get; init; } = [];
    public List<ChatMessage> Messages { get; init; } = [];
    public List<DutySlot> Duty { get; init; } = [];
    public List<TrailSegment> Trails { get; init; } = [];
    public Dictionary<string, double> Km { get; init; } = new();
    public Dictionary<string, int> Shifts { get; init; } = new();
    public string ChallengeName { get; init; } = "";
    public double GoalKm { get; init; }
    public DateTime SeasonEnd { get; init; }
    public int Online { get; set; }

    public Member Member(string id) => Members.Find(m => m.Id == id) ?? Me;
}
