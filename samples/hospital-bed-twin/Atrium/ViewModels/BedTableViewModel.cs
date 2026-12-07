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

public enum TableRowKind { Department, Ward, Bed }

/// <summary>One row of the bed table: a department, a ward or a bed.</summary>
public sealed partial class TableRow : RowBase
{
    public required TableRowKind Kind { get; init; }
    public required BedTableViewModel Owner { get; init; }
    public Department? Department { get; init; }
    public Ward? Ward { get; init; }
    public Bed? Bed { get; init; }
    public ObservableCollection<TableRow> Children { get; } = new();
    public bool HasChildren => Children.Count > 0;
    [ObservableProperty] public partial bool IsExpanded { get; set; }

    IEnumerable<Bed> AllBeds => Kind switch
    {
        TableRowKind.Department => Department!.Wards.SelectMany(w => w.Beds),
        TableRowKind.Ward => Ward!.Beds,
        _ => [Bed!],
    };

    public bool IsBed => Kind == TableRowKind.Bed;
    public bool IsGroup => Kind != TableRowKind.Bed;
    public string Name => Kind switch
    {
        TableRowKind.Department => Department!.Name,
        TableRowKind.Ward => Ward!.Name + (Ward.IsClosed ? " (closed)" : ""),
        _ => Bed!.Code,
    };
    public FontWeight Weight => Kind == TableRowKind.Department ? FontWeight.SemiBold : Kind == TableRowKind.Ward ? FontWeight.Medium : FontWeight.Normal;
    public IBrush Tint => Kind == TableRowKind.Bed ? Bed!.Department.TintBrush : (Department ?? Ward!.Department).TintBrush;
    public IBrush Deep => Kind == TableRowKind.Bed ? Bed!.Department.DeepBrush : (Department ?? Ward!.Department).DeepBrush;
    public string Floor => Kind switch
    {
        TableRowKind.Department => Owner.Main.Hospital.Floors[Department!.Floor].LevelName,
        TableRowKind.Ward => Owner.Main.Hospital.Floors[Ward!.Floor].LevelName,
        _ => Bed!.Floor.LevelName,
    };
    public int FloorSort => Kind == TableRowKind.Bed ? Bed!.Floor.Level : Kind == TableRowKind.Ward ? Ward!.Floor : Department!.Floor;
    static string Plural(int n, string word) => n == 1 ? $"1 {word}" : $"{n} {word}s";
    public string RoomText => Kind == TableRowKind.Bed ? $"{Bed!.Room.Code} · {RoomNames.Accommodation(Bed.Room.Kind)}" : Kind == TableRowKind.Ward ? Plural(Ward!.Rooms.Count(r => r.HasBeds), "room") : Plural(Department!.Wards.Count, "ward");
    public string StatusLabel => Kind == TableRowKind.Bed ? StatusText.Of(Bed!.Status) : "";
    public int StatusSort => Kind == TableRowKind.Bed ? (int)Bed!.Status : -1;
    public IBrush Marker => Palette.Brush(Palette.MarkerOf(Kind == TableRowKind.Bed ? Bed!.Status : BedStatus.Available));
    public IBrush Bedding => Palette.Brush(Kind == TableRowKind.Bed && Bed!.Status != BedStatus.Available ? Palette.BeddingOf(Bed.Status) : Colors.White);
    public string Patient => Kind == TableRowKind.Bed ? Bed!.Patient is { } p ? $"{p.Name} · {p.Id}" : Bed.ReservedFor is { } r ? $"→ {r.Id}" : "" : "";
    public string Since => Kind == TableRowKind.Bed ? Bed!.StatusSince.ToString("ddd HH:mm") : "";
    public string Expected => Kind == TableRowKind.Bed ? Bed!.Status == BedStatus.Occupied ? Bed.Patient?.ExpectedDischarge?.ToString("ddd HH:mm") ?? "" : Bed.ExpectedFree?.ToString("ddd HH:mm") ?? "" : "";
    public double Occupancy => Owner.Main.Sim.Occupancy(AllBeds);
    public string OccupancyText => Kind == TableRowKind.Bed ? "" : $"{Occupancy:P0}";
    public double OccupancyBar => Kind == TableRowKind.Bed ? 0 : 72 * Math.Clamp(Occupancy, 0, 1);
    public string CountsText
    {
        get
        {
            if (Kind == TableRowKind.Bed) return "";
            var beds = AllBeds.ToList();
            return $"{beds.Count(b => b.Status == BedStatus.Occupied)} occ · {beds.Count(b => b.Status == BedStatus.Available)} free · {beds.Count}";
        }
    }

    /// <summary>The inline status editor: picking a status applies it through the simulation's rules.</summary>
    public Choice<BedStatus>? StatusChoice
    {
        get => Kind == TableRowKind.Bed ? BedTableViewModel.StatusChoices.First(c => c.Value == Bed!.Status) : null;
        set
        {
            if (value is null || Bed is null || value.Value == Bed.Status) return;
            var err = Owner.Main.Sim.SetBedStatus(Bed, value.Value);
            if (err is not null) Owner.Main.ShowToast($"{Bed.Code}: {err}");
            else Owner.Main.AfterAction($"{Bed.Code} set to {StatusText.Of(Bed.Status).ToLowerInvariant()}");
            Refresh();
        }
    }
    public bool CanEdit => Kind == TableRowKind.Bed && Bed!.Status != BedStatus.Occupied;
}

/// <summary>The high-density table of every bed, grouped by department and ward, with filters and inline editing.</summary>
public sealed partial class BedTableViewModel : ViewModelBase
{
    public MainViewModel Main { get; }
    public ObservableCollection<TableRow> Rows { get; } = new();
    public ObservableCollection<Choice<Department?>> DepartmentFilters { get; } = new();
    public static readonly Choice<BedStatus>[] StatusChoices = StatusText.All.Select(s => new Choice<BedStatus> { Label = StatusText.Of(s), Value = s }).ToArray();
    public Choice<BedStatus>[] StatusOptions => StatusChoices;
    public ObservableCollection<StatusFilter> StatusFilters { get; } = new();

    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial Choice<Department?>? Department { get; set; }
    [ObservableProperty] public partial TableRow? Selected { get; set; }
    [ObservableProperty] public partial bool ShowFloor { get; set; } = true;
    [ObservableProperty] public partial bool ShowRoom { get; set; } = true;
    [ObservableProperty] public partial bool ShowPatient { get; set; } = true;
    [ObservableProperty] public partial bool ShowSince { get; set; } = true;
    [ObservableProperty] public partial bool ShowExpected { get; set; } = true;
    [ObservableProperty] public partial bool ColumnsOpen { get; set; }
    [ObservableProperty] public partial string ResultText { get; set; } = "";

    public BedTableViewModel(MainViewModel main)
    {
        Main = main;
        DepartmentFilters.Add(new Choice<Department?> { Label = "All departments", Value = null });
        foreach (var d in main.Hospital.Departments) DepartmentFilters.Add(new Choice<Department?> { Label = d.Name, Value = d });
        Department = DepartmentFilters[0];
        foreach (var s in StatusText.All) StatusFilters.Add(new StatusFilter { Status = s, Owner = this });
        Rebuild();
    }

    partial void OnSearchChanged(string value) => Rebuild();
    partial void OnDepartmentChanged(Choice<Department?>? value) => Rebuild();
    partial void OnSelectedChanged(TableRow? value)
    {
        if (value?.Bed is { } b) { Main.SelectedBed = b; LocateRequested?.Invoke(b); }
        OnPropertyChanged(nameof(HasBedSelected));
    }

    public bool HasBedSelected => Selected?.Bed is not null;
    public event Action<Bed>? LocateRequested;

    bool _rebuilding;
    public void Rebuild()
    {
        if (StatusFilters.Count == 0) return;
        _rebuilding = true;
        var expanded = Rows.Where(r => r.IsExpanded).Select(r => r.Department).ToHashSet();
        var expandedWards = Rows.SelectMany(r => r.Children).Where(r => r.IsExpanded).Select(r => r.Ward).ToHashSet();
        bool firstBuild = Rows.Count == 0;
        Rows.Clear();
        var q = Search.Trim();
        var allowed = StatusFilters.Where(f => f.IsOn).Select(f => f.Status).ToHashSet();
        int shown = 0;
        bool filtering = q.Length > 0 || allowed.Count < 6;
        foreach (var d in Main.Hospital.Departments)
        {
            if (Department?.Value is { } only && only != d) continue;
            var dr = new TableRow { Kind = TableRowKind.Department, Department = d, Owner = this };
            foreach (var w in d.Wards)
            {
                var wr = new TableRow { Kind = TableRowKind.Ward, Ward = w, Owner = this };
                foreach (var b in w.Beds)
                {
                    if (!allowed.Contains(b.Status)) continue;
                    if (q.Length > 0 && !(b.Code.Contains(q, StringComparison.OrdinalIgnoreCase) || (b.Patient?.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) || (b.Patient?.Id.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)))
                        continue;
                    wr.Children.Add(new TableRow { Kind = TableRowKind.Bed, Bed = b, Owner = this });
                    shown++;
                }
                if (wr.Children.Count == 0) continue;
                wr.IsExpanded = filtering || expandedWards.Contains(w);
                dr.Children.Add(wr);
            }
            if (dr.Children.Count == 0) continue;
            dr.IsExpanded = firstBuild || filtering || expanded.Contains(d);
            Rows.Add(dr);
        }
        ResultText = $"{shown} of {Main.Hospital.Beds.Count} beds";
        _rebuilding = false;
        _rev = Main.Sim.Revision;
    }

    int _rev = -1;
    public void Refresh()
    {
        if (_rebuilding || Main.Sim.Revision == _rev) return;
        _rev = Main.Sim.Revision;
        foreach (var d in Rows)
        {
            d.Refresh();
            foreach (var w in d.Children)
            {
                w.Refresh();
                if (w.IsExpanded) foreach (var b in w.Children) b.Refresh();
            }
        }
    }

    [RelayCommand] void ToggleColumns() => ColumnsOpen = !ColumnsOpen;
    [RelayCommand] void ExpandAll() { foreach (var d in Rows) { d.IsExpanded = true; foreach (var w in d.Children) w.IsExpanded = true; } }
    [RelayCommand] void CollapseAll() { foreach (var d in Rows) { d.IsExpanded = false; foreach (var w in d.Children) w.IsExpanded = false; } }
    [RelayCommand] void OpenInModel() { if (Selected?.Bed is { } b) Main.ShowBed(b); }
    [RelayCommand] void ClearFilters() { foreach (var f in StatusFilters) f.SetQuiet(true); Search = ""; Department = DepartmentFilters[0]; Rebuild(); }
}

public sealed partial class StatusFilter : RowBase
{
    public required BedStatus Status { get; init; }
    public required BedTableViewModel Owner { get; init; }
    public string Label => StatusText.Of(Status);
    public IBrush Marker => Palette.Brush(Palette.MarkerOf(Status));
    bool _on = true;
    public bool IsOn { get => _on; set { if (SetProperty(ref _on, value)) Owner.Rebuild(); } }
    public void SetQuiet(bool v) { _on = v; OnPropertyChanged(nameof(IsOn)); }
}
