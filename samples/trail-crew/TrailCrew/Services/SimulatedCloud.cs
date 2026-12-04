using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using TrailCrew.Models;

namespace TrailCrew.Services;

/// <summary>
/// Stands in for the club's cloud database and real-time channel. The sample is hosted as static
/// files and cannot hold a secret, so the backend lives in memory: writes take a network-like
/// round trip, and <see cref="ListenAsync"/> pushes the activity of the other members
/// (chat, typing, RSVPs, duty confirmations, challenge distance) the way a live channel would.
/// </summary>
public sealed class SimulatedCloud : IClubCloud
{
    private static readonly (string Channel, int Member, string Text)[] Script =
    [
        ("general", 6, "Hill repeats crew, meet at the lower gate. Six reps with a jog down to recover."),
        ("trail-talk", 7, "Fresh snow above the saddle on Three Peaks. Poles are worth carrying."),
        ("carpool", 10, "Room for two from the north side on long run day, leaving at 6:20."),
        ("general", 1, "Hydration tables are packed in my car for the long run. One more pair of hands at km 14 would help."),
        ("trail-talk", 8, "Signal Hill ladder is dry and fast today. New personal best."),
        ("general", 4, "Has anyone got a spare headlamp for the night run? Mine died on Tuesday."),
        ("carpool", 11, "I can take three back after the race if anyone needs a lift."),
        ("general", 9, "Great turnout this week, ten of us on the ridge loop."),
        ("trail-talk", 12, "Is the Canal to Crest route marked past the reservoir?"),
        ("general", 5, "Duty rota is updated. Please confirm your shift so we can plan the stations."),
    ];

    private static readonly string[] Replies =
    [
        "Sounds good, see you out there.",
        "Nice one. I will bring a spare headlamp just in case.",
        "Count me in.",
        "Good shout, adding it to the plan.",
        "Agreed. Pace group leaders, take note.",
    ];

    private readonly Random _random = new(4117);
    private ClubData _data = null!;
    private int _nextId;
    private int _scriptIndex;
    private int _replyIndex;

    public event Action<CloudEvent>? Changed;

    public async Task<ClubData> ConnectAsync()
    {
        await Task.Delay(900);
        _data = SeedData.Create(DateTime.Now);
        return _data;
    }

    public async Task SetRunRsvpAsync(string runId, RsvpStatus status)
    {
        var run = _data.Runs.First(r => r.Id == runId);
        run.Rsvps[_data.Me.Id] = status;
        Raise(new CloudEvent(CloudEventKind.RunChanged, runId));
        await RoundTripAsync();
    }

    public async Task SetEventRsvpAsync(string eventId, RsvpStatus status)
    {
        var clubEvent = _data.Events.First(e => e.Id == eventId);
        clubEvent.Rsvps[_data.Me.Id] = status;
        Raise(new CloudEvent(CloudEventKind.EventChanged, eventId));
        await RoundTripAsync();
    }

    public async Task SendMessageAsync(string channelId, string text)
    {
        var message = new ChatMessage
        {
            Id = NewId(), ChannelId = channelId, AuthorId = _data.Me.Id, Text = text,
            SentAt = DateTime.Now, Pending = true,
        };
        _data.Messages.Add(message);
        Raise(new CloudEvent(CloudEventKind.MessageAdded, channelId, message));

        await RoundTripAsync();
        message.Pending = false;
        Raise(new CloudEvent(CloudEventKind.MessageUpdated, channelId, message));

        _ = ReplyAsync(channelId);
    }

    public async Task UpdateDutyAsync(string slotId, DutyAction action)
    {
        var slot = _data.Duty.First(s => s.Id == slotId);
        var me = _data.Me.Id;
        switch (action)
        {
            case DutyAction.Confirm:
            case DutyAction.KeepShift:
                slot.Status = DutyStatus.Confirmed;
                break;
            case DutyAction.RequestSwap:
                slot.Status = DutyStatus.SwapRequested;
                break;
            case DutyAction.Take:
            case DutyAction.Cover:
                if (slot.MemberId is { } previous)
                    _data.Shifts[previous] = Math.Max(0, _data.Shifts[previous] - 1);
                slot.MemberId = me;
                slot.Status = DutyStatus.Confirmed;
                _data.Shifts[me]++;
                PostSystem("general", "SysDuty", FirstName(_data.Me), "@Role" + slot.Role);
                break;
        }

        Raise(new CloudEvent(CloudEventKind.DutyChanged, slotId));
        await RoundTripAsync();
    }

    public async Task SetTrailLoggedAsync(string trailId, bool logged)
    {
        var trail = _data.Trails.First(t => t.Id == trailId);
        if (trail.Logged != logged)
        {
            trail.Logged = logged;
            var me = _data.Me.Id;
            _data.Km[me] = Math.Max(0, _data.Km[me] + (logged ? trail.DistanceKm : -trail.DistanceKm));
            if (logged)
                PostSystem("trail-talk", "SysTrail", FirstName(_data.Me), trail.Name);
        }

        Raise(new CloudEvent(CloudEventKind.ChallengeChanged, trailId));
        await RoundTripAsync();
    }

    public async Task ListenAsync()
    {
        await Task.Delay(2500);
        var first = true;
        while (true)
        {
            var roll = first ? 0 : _random.Next(100);
            first = false;

            if (roll < 50) await RemoteChatAsync();
            else if (roll < 75) RemoteRsvp();
            else if (roll < 88) RemoteDuty();
            else RemoteChallenge();

            if (_random.Next(3) == 0)
            {
                _data.Online = Math.Clamp(_data.Online + _random.Next(-1, 2), 4, 11);
                Raise(new CloudEvent(CloudEventKind.PresenceChanged));
            }

            await Task.Delay(_random.Next(5000, 9000));
        }
    }

    private async Task RemoteChatAsync()
    {
        var (channel, member, text) = Script[_scriptIndex++ % Script.Length];
        await TypeAndPostAsync(channel, $"m{member}", text);
    }

    private async Task ReplyAsync(string channelId)
    {
        await Task.Delay(1400);
        var member = _data.Members[1 + _random.Next(_data.Members.Count - 1)];
        await TypeAndPostAsync(channelId, member.Id, Replies[_replyIndex++ % Replies.Length]);
    }

    private async Task TypeAndPostAsync(string channelId, string memberId, string text)
    {
        Raise(new CloudEvent(CloudEventKind.TypingChanged, channelId, MemberId: memberId));
        await Task.Delay(2400);
        Raise(new CloudEvent(CloudEventKind.TypingChanged, channelId));

        var message = new ChatMessage
        {
            Id = NewId(), ChannelId = channelId, AuthorId = memberId, Text = text, SentAt = DateTime.Now,
        };
        _data.Messages.Add(message);
        Raise(new CloudEvent(CloudEventKind.MessageAdded, channelId, message));
    }

    private void RemoteRsvp()
    {
        if (_random.Next(3) == 0)
        {
            var clubEvent = _data.Events[_random.Next(_data.Events.Count)];
            if (PickUndecided(clubEvent.Rsvps) is not { } member) return;
            var going = Going(clubEvent.Rsvps) < clubEvent.Capacity && _random.Next(4) != 0;
            clubEvent.Rsvps[member.Id] = going ? RsvpStatus.Going : RsvpStatus.Maybe;
            Raise(new CloudEvent(CloudEventKind.EventChanged, clubEvent.Id));
            if (going) PostSystem("general", "SysRsvp", FirstName(member), clubEvent.Title);
        }
        else
        {
            var now = DateTime.Now;
            var open = _data.Runs.Where(r => !r.Cancelled && r.Start > now).ToList();
            if (open.Count == 0) return;
            var run = open[_random.Next(open.Count)];
            if (PickUndecided(run.Rsvps) is not { } member) return;
            var going = Going(run.Rsvps) < run.Capacity && _random.Next(4) != 0;
            run.Rsvps[member.Id] = going ? RsvpStatus.Going : RsvpStatus.Maybe;
            Raise(new CloudEvent(CloudEventKind.RunChanged, run.Id));
        }
    }

    private void RemoteDuty()
    {
        var slot = _data.Duty.FirstOrDefault(s => s.Status == DutyStatus.Pending && s.MemberId != _data.Me.Id);
        if (slot is null) return;
        slot.Status = DutyStatus.Confirmed;
        Raise(new CloudEvent(CloudEventKind.DutyChanged, slot.Id));
    }

    private void RemoteChallenge()
    {
        var member = _data.Members[1 + _random.Next(_data.Members.Count - 1)];
        _data.Km[member.Id] += Math.Round(3 + _random.NextDouble() * 6, 1);
        Raise(new CloudEvent(CloudEventKind.ChallengeChanged));
    }

    private Member? PickUndecided(Dictionary<string, RsvpStatus> rsvps)
    {
        var undecided = _data.Members
            .Where(m => m.Id != _data.Me.Id && rsvps.GetValueOrDefault(m.Id) == RsvpStatus.None)
            .ToList();
        return undecided.Count == 0 ? null : undecided[_random.Next(undecided.Count)];
    }

    private void PostSystem(string channelId, string key, params string[] args)
    {
        var message = new ChatMessage
        {
            Id = NewId(), ChannelId = channelId, SentAt = DateTime.Now, SystemKey = key, SystemArgs = args,
        };
        _data.Messages.Add(message);
        Raise(new CloudEvent(CloudEventKind.MessageAdded, channelId, message));
    }

    private static int Going(Dictionary<string, RsvpStatus> rsvps) => rsvps.Values.Count(v => v == RsvpStatus.Going);

    private static string FirstName(Member member) => member.Name.Split(' ')[0];

    private string NewId() => $"c{_nextId++}";

    private Task RoundTripAsync() => Task.Delay(_random.Next(500, 1100));

    private void Raise(CloudEvent cloudEvent) => Changed?.Invoke(cloudEvent);
}
