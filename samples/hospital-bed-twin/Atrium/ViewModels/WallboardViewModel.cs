using System;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Atrium.Models;

namespace Atrium.ViewModels;

public sealed class WallFloorRow : RowBase
{
    public required Floor Floor { get; init; }
    public required Simulation Sim { get; init; }
    public string Numeral => Floor.Numeral;
    public string Title => Floor.Title;
    public string Free => Floor.Beds.Count(b => b.Status == BedStatus.Available).ToString();
    public string Occupancy => $"{Sim.Occupancy(Floor.Beds):P0}";
    public bool IsCurrent { get; set; }
}

/// <summary>The wallboard: an architectural section of the whole building, big numbers and a floor that changes every few seconds.</summary>
public sealed partial class WallboardViewModel : ViewModelBase
{
    public MainViewModel Main { get; }
    public ObservableCollection<WallFloorRow> FloorRows { get; } = new();
    public ObservableCollection<LogRow> Activity { get; } = new();

    [ObservableProperty] public partial int CurrentLevel { get; set; } = 6;
    [ObservableProperty] public partial bool Cycling { get; set; } = true;
    [ObservableProperty] public partial bool FullScreen { get; set; }
    [ObservableProperty] public partial string OccupancyText { get; set; } = "";
    [ObservableProperty] public partial string FreeText { get; set; } = "";
    [ObservableProperty] public partial string WaitingText { get; set; } = "";
    [ObservableProperty] public partial string CleaningText { get; set; } = "";
    [ObservableProperty] public partial string DischargesText { get; set; } = "";
    [ObservableProperty] public partial string AdmissionsText { get; set; } = "";
    [ObservableProperty] public partial string FloorTitle { get; set; } = "";
    [ObservableProperty] public partial string FloorLine { get; set; } = "";
    [ObservableProperty] public partial double CycleProgress { get; set; }

    double _clock;
    const double Period = 9;

    public WallboardViewModel(MainViewModel main)
    {
        Main = main;
        foreach (var f in main.Hospital.Floors.OrderByDescending(f => f.Level)) FloorRows.Add(new WallFloorRow { Floor = f, Sim = main.Sim });
    }

    public void Tick(double dt)
    {
        if (Main.Section != Workspace.Wallboard || !Cycling) return;
        _clock += dt;
        CycleProgress = Math.Clamp(_clock / Period, 0, 1);
        if (_clock >= Period)
        {
            _clock = 0;
            CurrentLevel = (CurrentLevel + 6) % 7; // walk down the building, then start again at the top
        }
    }

    partial void OnCurrentLevelChanged(int value) => Refresh();

    public void Refresh()
    {
        var sim = Main.Sim;
        OccupancyText = $"{sim.Occupancy(sim.Hospital.Beds):P0}";
        FreeText = sim.Count(BedStatus.Available).ToString();
        WaitingText = sim.Patients.Count(p => p.State is PatientState.AwaitingBed or PatientState.Arrived).ToString();
        CleaningText = sim.Count(BedStatus.Cleaning).ToString();
        int day = (int)Math.Floor((sim.Now - sim.History.Start).TotalDays);
        DischargesText = (day < sim.History.DischargesByDay.Count ? sim.History.DischargesByDay[day].Count : 0).ToString();
        AdmissionsText = (day < sim.History.AdmissionsByDay.Count ? sim.History.AdmissionsByDay[day].Count : 0).ToString();
        var f = sim.Hospital.Floors[CurrentLevel];
        FloorTitle = $"{f.LevelName} · {f.Title}";
        FloorLine = string.Join("   ", f.Wards.Select(w => $"{w.Name} {w.Beds.Count(b => b.Status == BedStatus.Available)} free of {w.Beds.Count}"));
        foreach (var r in FloorRows) { r.IsCurrent = r.Floor.Level == CurrentLevel; r.Refresh(); }
        ListSync.Sync(Activity, sim.Log.Take(6).ToList(), r => r.Entry, e => new LogRow { Entry = e });
    }

    [RelayCommand] void ToggleCycling() => Cycling = !Cycling;
    [RelayCommand] void Next() { _clock = 0; CurrentLevel = (CurrentLevel + 6) % 7; }
    [RelayCommand] void Previous() { _clock = 0; CurrentLevel = (CurrentLevel + 1) % 7; }
    [RelayCommand] void ShowFloor(WallFloorRow r) { _clock = 0; CurrentLevel = r.Floor.Level; }

    [RelayCommand]
    void ToggleFullScreen()
    {
        FullScreen = !FullScreen;
        AppServices.SetFullScreen?.Invoke(FullScreen);
    }

    [RelayCommand]
    void Exit()
    {
        if (FullScreen) { FullScreen = false; AppServices.SetFullScreen?.Invoke(false); }
        Main.Section = Workspace.Model;
    }
}
