using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quartermaster.Drawing;
using Quartermaster.Models;

namespace Quartermaster.ViewModels;

public static class Fmt
{
    public static string D(DateTime d) => d.ToString("dd MMM yy", CultureInfo.InvariantCulture).ToUpperInvariant();
    public static string D(DateTime? d) => d == null ? "--" : D(d.Value);
    public static string M(double v) => "EUR " + v.ToString("N0", CultureInfo.InvariantCulture);
    public static string Rel(DateTime d)
    {
        int n = (int)(d - DataStore.Today).TotalDays;
        return n == 0 ? "TODAY" : n > 0 ? $"IN {n} D" : $"{-n} D AGO";
    }
}

public sealed record KV(string Label, string Value);
public sealed record Line4(string A, string B, string C, string D, IBrush? Brush = null);

public abstract partial class WorkspaceVm : ObservableObject
{
    protected WorkspaceVm(MainViewModel main) => Main = main;
    public MainViewModel Main { get; }
    public DataStore Store => Main.Store;
    /// <summary>Re-reads the store. Called when the workspace is shown and after every change.</summary>
    public abstract void Refresh();
    /// <summary>Bumped on every refresh so custom-drawn controls repaint even though their bound objects are the same.</summary>
    [ObservableProperty] private int _revision;
}

public partial class NavItem : ObservableObject
{
    public required string No { get; init; }
    public required string Title { get; init; }
    public required WorkspaceVm Vm { get; init; }
    [ObservableProperty] private bool _isActive;
}

public partial class MainViewModel : ViewModelBase
{
    public DataStore Store { get; } = new();
    public InventoryVm Inventory { get; }
    public AvailabilityVm Availability { get; }
    public MaintenanceVm Maintenance { get; }
    public InspectionVm Inspection { get; }
    public WarehouseVm Warehouse { get; }
    public ProcurementVm Procurement { get; }
    public PersonnelVm Personnel { get; }
    public AnalysisVm Analysis { get; }
    public ReportsVm Reports { get; }
    public IReadOnlyList<NavItem> Nav { get; }

    public string Organisation => "ALDERMARK JOINT MATERIEL AGENCY";
    public string FacilityName => "CENTRAL DEPOT 04 · HOLLOWAY RIDGE";
    public string Period => "DEC 2026 · WK 50";
    public string TodayText => Fmt.D(DataStore.Today);

    [ObservableProperty] private WorkspaceVm _current;
    [ObservableProperty] private DossierVm? _dossier;
    [ObservableProperty] private string _syncState = "";
    [ObservableProperty] private string _syncDetail = "";
    [ObservableProperty] private bool _hasChanges;
    [ObservableProperty] private string _notice = "REGISTER LOADED · 260 ASSETS · 5 FACILITIES";
    [ObservableProperty] private string? _exportText;
    [ObservableProperty] private string _exportName = "";

    /// <summary>Set by the view: saves text through the platform storage provider. Returns "saved", "cancelled" or "unavailable".</summary>
    public Func<string, string, Task<string>>? Saver { get; set; }
    public Func<string, Task>? Copier { get; set; }

    public MainViewModel()
    {
        Inventory = new(this); Availability = new(this); Maintenance = new(this); Inspection = new(this); Warehouse = new(this);
        Procurement = new(this); Personnel = new(this); Analysis = new(this); Reports = new(this);
        var vms = new (string, WorkspaceVm)[]
        {
            ("INVENTORY", Inventory), ("AVAILABILITY", Availability), ("MAINTENANCE", Maintenance), ("INSPECTION", Inspection), ("WAREHOUSING", Warehouse),
            ("PROCUREMENT", Procurement), ("PERSONNEL", Personnel), ("ANALYSIS", Analysis), ("REPORTS", Reports),
        };
        Nav = vms.Select((v, i) => new NavItem { No = $"{i + 1:D2}", Title = v.Item1, Vm = v.Item2 }).ToList();
        _current = Inventory;
        Nav[0].IsActive = true;
        Inventory.Refresh();
        UpdateSync();
        Store.Changed += OnStoreChanged;
    }

    void OnStoreChanged()
    {
        UpdateSync();
        Current.Refresh();
        if (Dossier != null)
        {
            var a = Store.AssetById(Dossier.Asset.Id);
            if (a == null) Dossier = null;
            else if (!ReferenceEquals(a, Dossier.Asset)) Dossier = new DossierVm(this, a);
            else Dossier.Refresh();
        }
    }

    void UpdateSync()
    {
        HasChanges = Store.ChangeCount > 0;
        SyncState = HasChanges ? $"{Store.ChangeCount} LOCAL CHANGE{(Store.ChangeCount == 1 ? "" : "S")} HELD" : "BASELINE · NO LOCAL CHANGES";
        SyncDetail = $"LOCAL STORE · SAVED {Store.LastSaved:HH:mm:ss}";
    }

    [RelayCommand]
    void Go(NavItem item) => Show(item.Vm);

    public void Show(WorkspaceVm vm)
    {
        foreach (var n in Nav) n.IsActive = n.Vm == vm;
        vm.Refresh();
        Current = vm;
    }

    [RelayCommand]
    void OpenDossier(Asset? a)
    {
        if (a != null) Dossier = new DossierVm(this, a);
    }

    [RelayCommand]
    void CloseDossier() => Dossier = null;

    [RelayCommand]
    void Sync()
    {
        Store.Touch();
        Notice = "LOCAL STORE RE-SYNCHRONISED";
    }

    [RelayCommand]
    void Restore()
    {
        Dossier = null;
        Store.Reset();
        Notice = "BASELINE REGISTER RESTORED · LOCAL CHANGES DISCARDED";
    }

    public async Task ExportAsync(string name, string content)
    {
        string result = "unavailable";
        if (Saver != null)
        {
            try { result = await Saver(name, content); }
            catch (Exception) { result = "unavailable"; }
        }
        if (result == "saved") Notice = $"EXPORTED {name.ToUpperInvariant()}";
        else if (result == "cancelled") Notice = "EXPORT CANCELLED";
        else
        {
            // The platform has no save dialog: show the text so it can be copied instead.
            ExportName = name;
            ExportText = content;
        }
    }

    [RelayCommand]
    void CloseExport() => ExportText = null;

    [RelayCommand]
    async Task CopyExport()
    {
        if (ExportText != null && Copier != null)
        {
            await Copier(ExportText);
            Notice = $"COPIED {ExportName.ToUpperInvariant()} TO CLIPBOARD";
        }
    }
}

public partial class SubRow : ObservableObject
{
    public int Index { get; init; }
    public required string No { get; init; }
    public required string Name { get; init; }
    public double Value { get; init; }
    public required string CondText { get; init; }
    public required IBrush Brush { get; init; }
    [ObservableProperty] private bool _isSelected;

    public static List<SubRow> For(Asset a, int selected) =>
        Catalog.SubsOf(a.Category).Select((s, i) => new SubRow
        {
            Index = i, No = $"{i + 1}", Name = s.Name.ToUpperInvariant(), Value = a.SubCond[i], CondText = $"{a.SubCond[i]:0}%",
            Brush = Ink.Score(a.SubCond[i]), IsSelected = i == selected
        }).ToList();
}

/// <summary>The technical dossier for one asset, shown as an overlay above whichever workspace opened it.</summary>
public partial class DossierVm : ObservableObject
{
    readonly MainViewModel _main;
    public Asset Asset { get; }

    public DossierVm(MainViewModel main, Asset asset)
    {
        _main = main;
        Asset = asset;
        Specs = asset.Model.Specs.Select(s => new KV(s.Label.ToUpperInvariant(), s.Value.ToUpperInvariant()))
            .Append(new KV("SUBSYSTEMS ON RECORD", Catalog.SubsOf(asset.Category).Length.ToString()))
            .Append(new KV("YEAR OF MANUFACTURE", asset.Year.ToString())).ToList();
        Refresh();
    }

    public string Id => Asset.Id;
    public string Serial => Asset.Serial;
    public EquipModel Model => Asset.Model;
    public string ModelName => Asset.Model.Name.ToUpperInvariant();
    public string CategoryName => Catalog.CatName(Asset.Category);
    public string FacilityText => $"{Asset.Facility.Code} · {Asset.Facility.Name.ToUpperInvariant()}";
    public string Pool => Asset.Pool.ToUpperInvariant();
    public string Year => Asset.Year.ToString();
    public IReadOnlyList<KV> Specs { get; }
    public string[] Tabs { get; } = { "SPECIFICATION", "COMPONENTS", "INSPECTIONS", "MAINTENANCE" };

    [ObservableProperty] private int _tabIx;
    [ObservableProperty] private int _selectedSub;
    [ObservableProperty] private int _revision;
    [ObservableProperty] private string _gradeText = "", _grade = "", _scoreText = "", _statusText = "", _usage = "", _location = "", _position = "";
    [ObservableProperty] private string _lastService = "", _nextDue = "", _subTitle = "", _subDetail = "";
    [ObservableProperty] private IBrush _gradeBrush = Ink.Olive, _statusBrush = Ink.Olive;
    [ObservableProperty] private IReadOnlyList<SubRow> _subs = Array.Empty<SubRow>();
    [ObservableProperty] private IReadOnlyList<Line4> _inspections = Array.Empty<Line4>(), _findings = Array.Empty<Line4>(), _history = Array.Empty<Line4>();
    [ObservableProperty] private bool _noFindings;

    public bool IsSpec => TabIx == 0;
    public bool IsComponents => TabIx == 1;
    public bool IsInspections => TabIx == 2;
    public bool IsMaintenance => TabIx == 3;

    partial void OnTabIxChanged(int value)
    {
        OnPropertyChanged(nameof(IsSpec)); OnPropertyChanged(nameof(IsComponents));
        OnPropertyChanged(nameof(IsInspections)); OnPropertyChanged(nameof(IsMaintenance));
    }

    partial void OnSelectedSubChanged(int value) => Refresh();

    public void Refresh()
    {
        var a = Asset;
        Grade = a.Grade; GradeText = a.GradeText; GradeBrush = Ink.Grade(a.Grade); ScoreText = $"{a.Score:0} / 100";
        StatusText = Catalog.StatusName(a.Status); StatusBrush = Ink.Status(a.Status);
        Usage = a.UsageText.ToUpperInvariant(); Location = a.Location.ToUpperInvariant();
        var last = a.LastCompleted; var next = a.NextOpen;
        LastService = last == null ? "NO RECORD" : $"{Fmt.D(last.End)} · {last.Id}";
        NextDue = next == null ? "NOTHING SCHEDULED" : $"{Fmt.D(next.Start)} · {Catalog.TaskTypeName(next.Type)}";
        int sel = Math.Clamp(SelectedSub, 0, 7);
        Subs = SubRow.For(a, sel);
        var sd = Catalog.SubsOf(a.Category)[sel];
        SubTitle = $"REF {sel + 1} · {sd.Name.ToUpperInvariant()}";
        int nf = a.Findings.Count(f => f.Sub == sel), nt = a.Tasks.Count(t => t.Sub == sel && t.Type is TaskType.Repair or TaskType.Service or TaskType.Overhaul);
        SubDetail = $"CONDITION {a.SubCond[sel]:0}% · {nf} FINDING{(nf == 1 ? "" : "S")} · {nt} WORK ORDER{(nt == 1 ? "" : "S")} ON RECORD";
        Inspections = a.Inspections.Select(i => new Line4(Fmt.D(i.Date), i.Ref, $"{i.Outcome} · {i.Inspector.ToUpperInvariant()}", i.Remarks,
            i.Outcome == "PASS" ? Ink.Status(AdminStatus.Available) : Ink.Status(AdminStatus.Maintenance))).ToList();
        Findings = a.Findings.Select(f => new Line4(Fmt.D(f.Date), Finding.SeverityNames[f.Severity],
            $"REF {f.Sub + 1} · {Catalog.SubsOf(a.Category)[f.Sub].Name.ToUpperInvariant()}", f.Text,
            f.Severity >= 2 ? Ink.Status(AdminStatus.AwaitingParts) : Ink.Status(AdminStatus.Maintenance))).ToList();
        NoFindings = Findings.Count == 0;
        History = a.Tasks.OrderByDescending(t => t.Start).Select(t => new Line4($"{Fmt.D(t.Start)}\n{t.Days} DAY{(t.Days == 1 ? "" : "S")}", t.Id,
            $"{t.Title.ToUpperInvariant()} · {t.Tech.Name.ToUpperInvariant()}", $"{Catalog.TaskStateName(t.State)} · {Fmt.M(t.Cost)}", Ink.Task(t.Type))).ToList();
        var list = _main.Inventory.Filtered;
        int ix = list.IndexOf(a);
        Position = ix >= 0 ? $"{ix + 1} OF {list.Count}" : "";
        Revision++;
    }

    [RelayCommand]
    void SelectSub(SubRow r) => SelectedSub = r.Index;

    [RelayCommand]
    void Tab(string name) => TabIx = Array.IndexOf(Tabs, name);

    [RelayCommand]
    void Step(string dir)
    {
        var list = _main.Inventory.Filtered;
        if (list.Count == 0) return;
        int ix = list.IndexOf(Asset);
        ix = ix < 0 ? 0 : (ix + (dir == "next" ? 1 : -1) + list.Count) % list.Count;
        _main.Dossier = new DossierVm(_main, list[ix]) { TabIx = TabIx };
    }

    [RelayCommand]
    void ScheduleInspection()
    {
        _main.Store.AddTask(Asset, TaskType.Inspection, 2, 1);
        _main.Notice = $"INSPECTION RAISED FOR {Asset.Id} · {Fmt.D(DataStore.Today.AddDays(2))}";
        TabIx = 3;
    }

    [RelayCommand]
    void OpenInspection()
    {
        var a = Asset;
        _main.Dossier = null;
        _main.Inspection.Open(a, SelectedSub);
    }

    [RelayCommand]
    void ViewSchedule()
    {
        var a = Asset;
        _main.Dossier = null;
        _main.Maintenance.Focus(a);
    }
}
