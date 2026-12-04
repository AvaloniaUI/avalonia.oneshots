using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.Input;
using TrailCrew.Localization;
using TrailCrew.Models;
using TrailCrew.Services;
using TrailCrew.Theme;

namespace TrailCrew.ViewModels;

/// <summary>Volunteer and hydration-station duty rotation.</summary>
public class DutyViewModel : ViewModelBase
{
    private readonly IClubCloud _cloud;
    private readonly SyncTracker _sync;
    private readonly List<DutySlotVm> _slots = [];
    private ClubData? _data;

    public DutyViewModel(IClubCloud cloud, SyncTracker sync)
    {
        _cloud = cloud;
        _sync = sync;
    }

    public ObservableCollection<DutyDayVm> Days { get; } = [];

    public ObservableCollection<RotationVm> Rotation { get; } = [];

    public int OpenCount => _data?.Duty.Count(s => s.Status == DutyStatus.Open) ?? 0;

    private DutySlot? NextMine => _data?.Duty
        .Where(s => s.MemberId == _data.Me.Id)
        .OrderBy(s => s.Date)
        .FirstOrDefault();

    public bool HasNextShift => NextMine is not null;
    public string NextShiftTitle => NextMine is { } slot ? DutySlotVm.Describe(slot) : "";
    public string NextShiftWhen => NextMine is { } slot ? $"{Loc.Date(slot.Date)} · {slot.RunTitle}" : "";
    public string NextShiftStatus => NextMine is { } slot ? Loc.T("Duty" + slot.Status) : "";

    public void Load(ClubData data)
    {
        _data = data;
        foreach (var group in data.Duty.GroupBy(s => s.Date).OrderBy(g => g.Key))
        {
            var day = new DutyDayVm(group.Key, group.First().RunTitle, group.ToList(), data, this);
            _slots.AddRange(day.Slots);
            Days.Add(day);
        }

        BuildRotation();
    }

    /// <summary>Called on any duty change and on a language switch.</summary>
    public void Refresh()
    {
        foreach (var day in Days) day.RefreshAll();
        foreach (var slot in _slots) slot.RefreshAll();
        BuildRotation();
        RefreshAll();
    }

    internal bool HasShiftOn(DateTime date) =>
        _data is not null && _data.Duty.Any(s => s.Date == date && s.MemberId == _data.Me.Id);

    internal void Act(DutySlotVm slot, DutyAction action) =>
        _ = _sync.Run(_cloud.UpdateDutyAsync(slot.Id, action));

    private void BuildRotation()
    {
        if (_data is null) return;
        Rotation.Clear();
        var position = 1;
        foreach (var member in _data.Members.OrderBy(m => _data.Shifts[m.Id]).ThenBy(m => m.Name))
        {
            Rotation.Add(new RotationVm(position, member, _data.Shifts[member.Id], member.Id == _data.Me.Id));
            position++;
        }
    }
}

public class DutyDayVm : ViewModelBase
{
    private readonly DateTime _date;
    private readonly List<DutySlot> _models;

    public DutyDayVm(DateTime date, string runTitle, List<DutySlot> slots, ClubData data, DutyViewModel owner)
    {
        _date = date;
        _models = slots;
        RunTitle = runTitle;
        Slots = slots.Select(s => new DutySlotVm(s, data, owner)).ToList();
    }

    public string RunTitle { get; }
    public List<DutySlotVm> Slots { get; }

    public string DateText => Loc.Date(_date).ToUpperInvariant();

    private int Open => _models.Count(s => s.Status == DutyStatus.Open);
    public bool HasOpen => Open > 0;
    public string OpenText => HasOpen ? Loc.Count("OpenFmt", Open) : Loc.T("AllCovered");
    public IBrush OpenFg => HasOpen ? Palette.Amber : Palette.Teal;
    public IBrush OpenBg => HasOpen ? Palette.AmberSoft : Palette.TealSoft;
}

public partial class DutySlotVm : ViewModelBase
{
    private readonly DutySlot _slot;
    private readonly ClubData _data;
    private readonly DutyViewModel _owner;

    public DutySlotVm(DutySlot slot, ClubData data, DutyViewModel owner)
    {
        _slot = slot;
        _data = data;
        _owner = owner;
    }

    public string Id => _slot.Id;

    private Member? Assignee => _slot.MemberId is { } id ? _data.Member(id) : null;
    private bool IsMine => _slot.MemberId == _data.Me.Id;

    /// <summary>The slot is free for me to pick up: I have nothing else on that day.</summary>
    private bool CanPickUp => !IsMine && !_owner.HasShiftOn(_slot.Date);

    public bool IsOpen => _slot.Status == DutyStatus.Open;
    public bool IsHydration => _slot.Role == DutyRole.Hydration;
    public string RoleText => Loc.T("Role" + _slot.Role);
    public string StationText => _slot.Station;
    public bool HasStation => _slot.Station.Length > 0;

    public string AssigneeText => Assignee switch
    {
        null => Loc.T("NeedsVolunteer"),
        var member when IsMine => $"{member.Name} ({Loc.T("You")})",
        var member => member.Name,
    };

    public string Initials => Assignee?.Initials ?? "";
    public IBrush AvatarBrush => Assignee is { } member ? Palette.Avatar(member.ColorIndex) : Palette.Transparent;
    public IBrush RowBackground => IsMine ? Palette.TealSoft : Palette.Transparent;

    public string StatusText => Loc.T("Duty" + _slot.Status);

    public IBrush StatusFg => _slot.Status switch
    {
        DutyStatus.Confirmed => Palette.Teal,
        DutyStatus.Open => Palette.Amber,
        DutyStatus.SwapRequested => Palette.Coral,
        _ => Palette.Muted,
    };

    public IBrush StatusBg => _slot.Status switch
    {
        DutyStatus.Confirmed => Palette.TealSoft,
        DutyStatus.Open => Palette.AmberSoft,
        DutyStatus.SwapRequested => Palette.CoralSoft,
        _ => Palette.MutedSoft,
    };

    private DutyAction? Primary => _slot.Status switch
    {
        DutyStatus.Open when CanPickUp => DutyAction.Take,
        DutyStatus.SwapRequested when IsMine => DutyAction.KeepShift,
        DutyStatus.SwapRequested when CanPickUp => DutyAction.Cover,
        DutyStatus.Pending when IsMine => DutyAction.Confirm,
        _ => null,
    };

    private DutyAction? Secondary =>
        IsMine && _slot.Status is DutyStatus.Pending or DutyStatus.Confirmed ? DutyAction.RequestSwap : null;

    public bool HasPrimary => Primary is not null;
    public bool HasSecondary => Secondary is not null;
    public bool HasActions => HasPrimary || HasSecondary;

    public string PrimaryText => Primary switch
    {
        DutyAction.Take => Loc.T("ActTake"),
        DutyAction.KeepShift => Loc.T("ActKeep"),
        DutyAction.Cover => Loc.T("ActCover"),
        DutyAction.Confirm => Loc.T("ActConfirm"),
        _ => "",
    };

    public string SecondaryText => Loc.T("ActSwap");

    public static string Describe(DutySlot slot) =>
        slot.Station.Length > 0 ? $"{Loc.T("Role" + slot.Role)} · {slot.Station}" : Loc.T("Role" + slot.Role);

    [RelayCommand]
    private void RunPrimary()
    {
        if (Primary is { } action) _owner.Act(this, action);
    }

    [RelayCommand]
    private void RunSecondary()
    {
        if (Secondary is { } action) _owner.Act(this, action);
    }
}

public sealed class RotationVm
{
    public RotationVm(int position, Member member, int shifts, bool isMe)
    {
        Position = position.ToString();
        Name = isMe ? $"{member.Name} ({Loc.T("You")})" : member.Name;
        Initials = member.Initials;
        AvatarBrush = Palette.Avatar(member.ColorIndex);
        ShiftsText = Loc.Count("ShiftsFmt", shifts);
        IsNext = position == 1;
        RowBackground = isMe ? Palette.TealSoft : Palette.Transparent;
    }

    public string Position { get; }
    public string Name { get; }
    public string Initials { get; }
    public IBrush AvatarBrush { get; }
    public string ShiftsText { get; }
    public bool IsNext { get; }
    public IBrush RowBackground { get; }
}
