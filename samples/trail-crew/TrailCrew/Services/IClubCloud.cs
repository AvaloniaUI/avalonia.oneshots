using System;
using System.Threading.Tasks;
using TrailCrew.Models;

namespace TrailCrew.Services;

public enum DutyAction { Confirm, RequestSwap, KeepShift, Take, Cover }

public enum CloudEventKind
{
    RunChanged,
    EventChanged,
    MessageAdded,
    MessageUpdated,
    TypingChanged,
    PresenceChanged,
    DutyChanged,
    ChallengeChanged,
}

/// <summary>A change pushed over the real-time channel. Local writes echo through the same channel.</summary>
public sealed record CloudEvent(
    CloudEventKind Kind,
    string? Id = null,
    ChatMessage? Message = null,
    string? MemberId = null);

/// <summary>
/// The app's whole backend surface: a cloud database (reads and writes) plus a real-time
/// channel (<see cref="Changed"/>). View models depend only on this interface.
/// </summary>
public interface IClubCloud
{
    /// <summary>Raised for every change, whether made here or by another member.</summary>
    event Action<CloudEvent>? Changed;

    /// <summary>Opens the connection and returns the club's current state.</summary>
    Task<ClubData> ConnectAsync();

    /// <summary>Listens on the real-time channel until the app closes.</summary>
    Task ListenAsync();

    Task SetRunRsvpAsync(string runId, RsvpStatus status);

    Task SetEventRsvpAsync(string eventId, RsvpStatus status);

    Task SendMessageAsync(string channelId, string text);

    Task UpdateDutyAsync(string slotId, DutyAction action);

    Task SetTrailLoggedAsync(string trailId, bool logged);
}
