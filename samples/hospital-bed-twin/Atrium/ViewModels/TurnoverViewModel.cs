using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Atrium.Models;
using Atrium.Rendering;

namespace Atrium.ViewModels;

public sealed class HousekeeperRow : RowBase
{
    public required Housekeeper Keeper { get; init; }
    public required Simulation Sim { get; init; }
    public string Name => Keeper.Name;
    public string Initials => Keeper.Initials;
    public string Zone => Keeper.Zone;
    public IBrush Tint => Palette.Brush(Keeper.Tint);
    public string Status => Sim.IsOnShift(Keeper) ? Keeper.StatusText : "Off shift";
    public string Done => $"{Keeper.Completed} done";
    public bool OnShift => Sim.IsOnShift(Keeper);
    public double Opacity => OnShift ? 1 : 0.45;
}

public sealed class TimelineRow
{
    public required string Time { get; init; }
    public required string Text { get; init; }
    public required IBrush Dot { get; init; }
}

public sealed partial class TurnoverViewModel : ViewModelBase
{
    public MainViewModel Main { get; }
    public TurnoverViewModel(MainViewModel main) { Main = main; }

    public ObservableCollection<HousekeeperRow> Housekeepers { get; } = new();
    public ObservableCollection<TimelineRow> Timeline { get; } = new();
    public ObservableCollection<HousekeeperRow> Assignable { get; } = new();

    [ObservableProperty] public partial TurnoverJob? SelectedJob { get; set; }
    [ObservableProperty] public partial HousekeeperRow? AssignTo { get; set; }
    [ObservableProperty] public partial string AwaitingText { get; set; } = "0";
    [ObservableProperty] public partial string CleaningText { get; set; } = "0";
    [ObservableProperty] public partial string InspectionText { get; set; } = "0";
    [ObservableProperty] public partial string DueText { get; set; } = "0";
    [ObservableProperty] public partial string AverageText { get; set; } = "—";
    [ObservableProperty] public partial string ReadyText { get; set; } = "0";

    public bool HasJob => SelectedJob is not null;
    public string JobTitle => SelectedJob?.Bed.Code ?? "";
    public string JobPlace => SelectedJob is null ? "" : $"{SelectedJob.Bed.Ward.Name} · {SelectedJob.Bed.Floor.LevelName}";
    public string JobStage => SelectedJob is null ? "" : StatusText.Of(SelectedJob.Stage);
    public string JobEta => SelectedJob is null ? "" : SelectedJob.Stage == TurnoverStage.Ready ? $"Available since {SelectedJob.ReadyAt:HH:mm}" : $"Estimated available {SelectedJob.EstimatedReady:HH:mm} ({Fmt.Until(Main.Sim.Now, SelectedJob.EstimatedReady)})";
    public string JobKeeper => SelectedJob?.Housekeeper?.Name ?? "Not yet assigned";
    public string JobDischarged => SelectedJob is null ? "" : $"Discharged {SelectedJob.DischargedAt:HH:mm}" + (SelectedJob.PatientId.Length > 0 ? $" · {SelectedJob.PatientId}" : "");
    public bool CanAssign => SelectedJob?.Stage == TurnoverStage.AwaitingClean;
    public bool CanComplete => SelectedJob?.Stage == TurnoverStage.Inspection;

    /// <summary>Patients whose discharge is due soon: the first lane of the track.</summary>
    public List<Bed> DischargeDue { get; private set; } = new();

    partial void OnSelectedJobChanged(TurnoverJob? value)
    {
        AssignTo = null;
        BuildTimeline();
        Announce();
    }

    void Announce()
    {
        foreach (var n in new[] { nameof(HasJob), nameof(JobTitle), nameof(JobPlace), nameof(JobStage), nameof(JobEta), nameof(JobKeeper), nameof(JobDischarged), nameof(CanAssign), nameof(CanComplete) })
            OnPropertyChanged(n);
    }

    void BuildTimeline()
    {
        Timeline.Clear();
        if (SelectedJob is not { } j) return;
        var code = j.Bed.Code;
        var entries = Main.Sim.Log.Where(e => e.BedCode == code && e.Time >= j.DischargedAt.AddMinutes(-1)).OrderBy(e => e.Time).ToList();
        foreach (var e in entries)
            Timeline.Add(new TimelineRow { Time = e.Time.ToString("HH:mm"), Text = e.Text, Dot = Palette.Brush(e.Kind switch { LogKind.Discharge => Palette.MarkerOf(BedStatus.Occupied), LogKind.Housekeeping => Palette.MarkerOf(BedStatus.Cleaning), LogKind.Status => Palette.MarkerOf(BedStatus.Available), _ => Palette.Ink3 }) });
        if (Timeline.Count == 0)
            Timeline.Add(new TimelineRow { Time = j.DischargedAt.ToString("HH:mm"), Text = $"{code} entered turnover", Dot = Palette.Brush(Palette.MarkerOf(BedStatus.Cleaning)) });
        if (j.Stage != TurnoverStage.Ready)
            Timeline.Add(new TimelineRow { Time = j.EstimatedReady.ToString("HH:mm"), Text = "Estimated available (projected)", Dot = Palette.Brush(Palette.Ink3) });
    }

    int _rev = -1;
    public void Refresh()
    {
        var sim = Main.Sim;
        ListSync.Sync(Housekeepers, sim.Housekeepers, r => r.Keeper, k => new HousekeeperRow { Keeper = k, Sim = sim });
        foreach (var r in Housekeepers) r.Refresh();
        if (sim.Revision == _rev) { Announce(); return; }
        _rev = sim.Revision;
        var jobs = sim.Turnover;
        AwaitingText = jobs.Count(j => j.Stage == TurnoverStage.AwaitingClean).ToString();
        CleaningText = jobs.Count(j => j.Stage == TurnoverStage.Cleaning).ToString();
        InspectionText = jobs.Count(j => j.Stage == TurnoverStage.Inspection).ToString();
        ReadyText = jobs.Count(j => j.Stage == TurnoverStage.Ready).ToString();
        DischargeDue = sim.InHouse.Where(p => p.ExpectedDischarge is { } d && d < sim.Now.AddHours(4) && p.Bed is not null)
            .OrderBy(p => p.ExpectedDischarge).Take(14).Select(p => p.Bed!).ToList();
        DueText = DischargeDue.Count.ToString();
        var since = sim.Now.AddHours(-24);
        var recent = sim.History.Episodes.Where(e => e.Kind == EpisodeKind.Turnover && e.End > since && e.End <= sim.Now).ToList();
        var done = jobs.Where(j => j.ReadyAt is { } r && r > since).Select(j => (j.ReadyAt!.Value - j.DischargedAt).TotalMinutes).ToList();
        var all = recent.Select(e => (e.End - e.Start).TotalMinutes).Concat(done).ToList();
        AverageText = all.Count > 0 ? $"{all.Average():0} min" : "—";
        if (SelectedJob is not null && !jobs.Contains(SelectedJob)) SelectedJob = null;
        var free = sim.Housekeepers.Where(k => sim.IsOnShift(k) && (k.Job is null || k.Job.Stage == TurnoverStage.AwaitingClean)).ToList();
        ListSync.Sync(Assignable, free, r => r.Keeper, k => Housekeepers.First(h => h.Keeper == k));
        BuildTimeline();
        Announce();
    }

    [RelayCommand]
    void Assign()
    {
        if (SelectedJob is not { } j || AssignTo is null) return;
        Main.Sim.AssignHousekeeper(j, AssignTo.Keeper);
        Main.AfterAction($"{AssignTo.Name} assigned to {j.Bed.Code}");
    }

    [RelayCommand]
    void Complete()
    {
        if (SelectedJob is not { } j) return;
        Main.Sim.CompleteInspection(j);
        Main.AfterAction($"{j.Bed.Code} passed inspection and is available");
    }

    [RelayCommand] void Locate() { if (SelectedJob is { } j) Main.ShowBed(j.Bed); }
}
