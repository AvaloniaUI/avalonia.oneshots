using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TrailCrew.Localization;
using TrailCrew.Models;
using TrailCrew.Services;
using TrailCrew.Theme;

namespace TrailCrew.ViewModels;

/// <summary>Club events with RSVP tracking.</summary>
public class EventsViewModel : ViewModelBase
{
    private readonly IClubCloud _cloud;
    private readonly SyncTracker _sync;

    public EventsViewModel(IClubCloud cloud, SyncTracker sync)
    {
        _cloud = cloud;
        _sync = sync;
    }

    public ObservableCollection<EventVm> Events { get; } = [];

    public void Load(ClubData data)
    {
        foreach (var clubEvent in data.Events.OrderBy(e => e.Start))
            Events.Add(new EventVm(clubEvent, data, this));
    }

    public void OnEventChanged(string id) => Events.FirstOrDefault(e => e.Id == id)?.Refresh();

    public void Refresh()
    {
        foreach (var clubEvent in Events) clubEvent.Refresh();
    }

    internal void SetRsvp(EventVm clubEvent, RsvpStatus status) =>
        _ = _sync.Run(_cloud.SetEventRsvpAsync(clubEvent.Id, status));
}

public partial class EventVm : ViewModelBase
{
    private readonly ClubEvent _event;
    private readonly ClubData _data;
    private readonly EventsViewModel _owner;

    public EventVm(ClubEvent clubEvent, ClubData data, EventsViewModel owner)
    {
        _event = clubEvent;
        _data = data;
        _owner = owner;
        BuildResponders();
    }

    public ObservableCollection<ResponderVm> Responders { get; } = [];

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    public string Id => _event.Id;
    public string Title => _event.Title;
    public string Location => _event.Location;
    public string Blurb => _event.Blurb;

    public string KindText => Loc.T("Kind" + _event.Kind);
    public string MonthText => Loc.Months[_event.Start.Month - 1].ToUpperInvariant();
    public string DayNumber => _event.Start.Day.ToString();
    public string WhenText => $"{Loc.Date(_event.Start)} · {Loc.Time(_event.Start)}";
    public string RsvpByText => Loc.F("RsvpByFmt", Loc.Date(_event.RsvpBy));

    public string InText
    {
        get
        {
            var days = (_event.Start.Date - DateTime.Today).Days;
            return days switch
            {
                <= 0 => Loc.T("StToday"),
                1 => Loc.T("Tomorrow"),
                _ => Loc.F("InDaysFmt", days),
            };
        }
    }

    private RsvpStatus Mine => _event.Rsvps.GetValueOrDefault(_data.Me.Id);
    private int Count(RsvpStatus status) => _event.Rsvps.Values.Count(v => v == status);

    public int GoingCount => Count(RsvpStatus.Going);
    public int MaybeCount => Count(RsvpStatus.Maybe);
    public int DeclinedCount => Count(RsvpStatus.Declined);
    public int AwaitingCount => _data.Members.Count - GoingCount - MaybeCount - DeclinedCount;

    public double GoingValue => GoingCount;
    public double CapacityValue => _event.Capacity;

    public string SpotsText => _event.Capacity - GoingCount is > 0 and var left
        ? Loc.Count("SpotsLeftFmt", left)
        : Loc.T("SpotsFull");

    public IBrush SpotsBrush => _event.Capacity - GoingCount <= 2 ? Palette.Amber : Palette.Muted;

    public bool IsGoing => Mine == RsvpStatus.Going;
    public bool IsMaybe => Mine == RsvpStatus.Maybe;
    public bool IsOut => Mine == RsvpStatus.Declined;
    public bool CanGo => IsGoing || GoingCount < _event.Capacity;

    public string ToggleText => Loc.T(IsExpanded ? "HideResponses" : "ShowResponses");

    public void Refresh()
    {
        BuildResponders();
        RefreshAll();
    }

    [RelayCommand]
    private void Rsvp(string status)
    {
        var chosen = Enum.Parse<RsvpStatus>(status);
        _owner.SetRsvp(this, chosen == Mine ? RsvpStatus.None : chosen);
    }

    [RelayCommand]
    private void Toggle() => IsExpanded = !IsExpanded;

    partial void OnIsExpandedChanged(bool value) => OnPropertyChanged(nameof(ToggleText));

    private void BuildResponders()
    {
        Responders.Clear();
        var ordered = _data.Members
            .Select(m => (Member: m, Status: _event.Rsvps.GetValueOrDefault(m.Id)))
            .OrderBy(x => x.Status switch
            {
                RsvpStatus.Going => 0, RsvpStatus.Maybe => 1, RsvpStatus.Declined => 2, _ => 3,
            });
        foreach (var (member, status) in ordered)
            Responders.Add(new ResponderVm(member, status, member.Id == _data.Me.Id));
    }
}

public sealed class ResponderVm
{
    public ResponderVm(Member member, RsvpStatus status, bool isMe)
    {
        Name = isMe ? Loc.T("You") : member.Name;
        Initials = member.Initials;
        AvatarBrush = Palette.Avatar(member.ColorIndex);
        StatusBrush = status switch
        {
            RsvpStatus.Going => Palette.Teal,
            RsvpStatus.Maybe => Palette.Amber,
            RsvpStatus.Declined => Palette.Coral,
            _ => Palette.Dim,
        };
        StatusText = Loc.T(status switch
        {
            RsvpStatus.Going => "StatGoing",
            RsvpStatus.Maybe => "StatMaybe",
            RsvpStatus.Declined => "StatDeclined",
            _ => "StatAwaiting",
        });
    }

    public string Name { get; }
    public string Initials { get; }
    public IBrush AvatarBrush { get; }
    public IBrush StatusBrush { get; }
    public string StatusText { get; }
}
