using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quartermaster.Controls;
using Quartermaster.Drawing;
using Quartermaster.Models;

namespace Quartermaster.ViewModels;

public partial class CheckItem : ObservableObject
{
    readonly Action<int> _toggle;
    readonly int _index;
    public CheckItem(string text, bool done, bool locked, int index, Action<int> toggle)
    {
        Text = text; _isDone = done; IsEditable = !locked; _index = index; _toggle = toggle;
    }
    public string Text { get; }
    public bool IsEditable { get; }
    [ObservableProperty] private bool _isDone;
    partial void OnIsDoneChanged(bool value) => _toggle(_index);
}

public sealed record LegendItem(string Name, IBrush Brush);
public sealed record PartLine(string PartNo, string Name, string Qty, string Stock, bool Short, string Location);

public partial class MaintenanceVm : WorkspaceVm
{
    public MaintenanceVm(MainViewModel main) : base(main)
    {
        CategoryOptions = new[] { "ALL CATEGORIES" }.Concat(Catalog.Categories.Select(Catalog.CatName)).ToArray();
        FacilityOptions = new[] { "ALL WORKSHOPS" }.Concat(Store.Facilities.Where(f => f.Maintenance).Select(f => $"{f.Code} · {f.Name.ToUpperInvariant()}")).ToArray();
        TechOptions = new[] { "ALL TECHNICIANS" }.Concat(Store.Techs.Select(t => $"{t.Id} · {t.Name.ToUpperInvariant()}")).ToArray();
        AssignOptions = Store.Techs.Select(t => $"{t.Name.ToUpperInvariant()} · {t.Trade.ToUpperInvariant()}").ToArray();
    }

    public string[] CategoryOptions { get; }
    public string[] FacilityOptions { get; }
    public string[] TechOptions { get; }
    public string[] AssignOptions { get; }
    public string[] ZoomOptions { get; } = { "2 WEEKS", "6 WEEKS", "12 WEEKS" };
    public IReadOnlyList<LegendItem> Legend { get; } =
        Enum.GetValues<TaskType>().Select(t => new LegendItem(Catalog.TaskTypeName(t), Ink.Task(t))).ToList();

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private int _categoryIx, _facilityIx, _techIx;
    [ObservableProperty] private bool _openOnly = true;
    [ObservableProperty] private int _zoomIx = 1;
    [ObservableProperty] private double _startDay = -6, _dayWidth = 22;
    [ObservableProperty] private IReadOnlyList<BoardRow> _rows = Array.Empty<BoardRow>();
    [ObservableProperty] private MaintTask? _selected;
    [ObservableProperty] private string _summary = "";

    // the expanded record of the selected work period
    [ObservableProperty] private bool _hasSelected, _canStart, _canComplete, _canEdit;
    [ObservableProperty] private string _recTitle = "", _recId = "", _recAsset = "", _recType = "", _recState = "", _recDates = "", _recCost = "", _recSub = "", _recFacility = "";
    [ObservableProperty] private IBrush _recBrush = Ink.Olive;
    [ObservableProperty] private int _assignIx = -1;
    [ObservableProperty] private IReadOnlyList<PartLine> _partLines = Array.Empty<PartLine>();
    [ObservableProperty] private IReadOnlyList<CheckItem> _checks = Array.Empty<CheckItem>();
    [ObservableProperty] private IReadOnlyList<Line4> _history = Array.Empty<Line4>();
    [ObservableProperty] private string _checkText = "", _partsText = "";
    bool _loading;
    double _viewWidth = 900;

    partial void OnSearchChanged(string value) => Build();
    partial void OnCategoryIxChanged(int value) => Build();
    partial void OnFacilityIxChanged(int value) => Build();
    partial void OnTechIxChanged(int value) => Build();
    partial void OnOpenOnlyChanged(bool value) => Build();
    partial void OnSelectedChanged(MaintTask? value) => Describe();
    partial void OnZoomIxChanged(int value) => ApplyZoom();

    partial void OnAssignIxChanged(int value)
    {
        if (_loading || Selected == null || value < 0) return;
        var tech = Store.Techs[value];
        if (tech != Selected.Tech)
        {
            Store.AssignTech(Selected, tech);
            Main.Notice = $"{Selected.Id} ASSIGNED TO {tech.Name.ToUpperInvariant()}";
        }
    }

    /// <summary>The board reports its width so a zoom preset always spans the same number of weeks.</summary>
    public void SetViewWidth(double w)
    {
        if (Math.Abs(w - _viewWidth) < 1) return;
        _viewWidth = w;
        // a resize only rescales the days: the first visible date stays where it is
        DayWidth = Math.Max(3, (_viewWidth - LabelWidth) / SpanDays);
    }

    double LabelWidth => _viewWidth < 560 ? 86 : 178;
    double SpanDays => new[] { 14, 42, 84 }[Math.Clamp(ZoomIx, 0, 2)];

    /// <summary>A change of span keeps the date at the centre of the board in place.</summary>
    void ApplyZoom()
    {
        double centre = StartDay + (_viewWidth - LabelWidth) / DayWidth / 2;
        DayWidth = Math.Max(3, (_viewWidth - LabelWidth) / SpanDays);
        StartDay = centre - SpanDays / 2;
    }

    public override void Refresh()
    {
        if (Selected != null) Selected = Store.Tasks.FirstOrDefault(t => t.Id == Selected.Id);
        Build();
    }

    void Build()
    {
        string q = Search.Trim();
        var workshops = Store.Facilities.Where(f => f.Maintenance).ToList();
        var tech = TechIx > 0 ? Store.Techs[TechIx - 1] : null;
        var rows = new List<BoardRow>();
        foreach (var a in Store.Assets)
        {
            if (CategoryIx > 0 && (int)a.Category != CategoryIx - 1) continue;
            if (q.Length > 0 && !a.Id.Contains(q, StringComparison.OrdinalIgnoreCase) && !a.Model.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                && !a.Tasks.Any(t => t.Id.Contains(q, StringComparison.OrdinalIgnoreCase))) continue;
            var tasks = a.Tasks.Where(t => (tech == null || t.Tech == tech) && (FacilityIx == 0 || t.Facility == workshops[FacilityIx - 1])).ToList();
            var open = tasks.Where(t => t.State != TaskState.Completed).ToList();
            if (tasks.Count == 0 || OpenOnly && open.Count == 0) continue;
            rows.Add(new BoardRow(a, tasks));
        }
        Rows = rows.OrderBy(r => r.Asset.Id).ToList();
        int n = Rows.Sum(r => r.Tasks.Count(t => t.State != TaskState.Completed));
        Summary = $"{Rows.Count} ASSETS · {n} OPEN WORK PERIODS";
        Describe();
        Revision++;
    }

    void Describe()
    {
        var t = Selected;
        HasSelected = t != null;
        if (t == null) return;
        _loading = true;
        RecTitle = t.Title.ToUpperInvariant(); RecId = t.Id;
        RecAsset = $"{t.Asset.Id} · {t.Asset.Model.Name.ToUpperInvariant()}";
        RecType = Catalog.TaskTypeName(t.Type); RecBrush = Ink.Task(t.Type);
        RecState = Catalog.TaskStateName(t.State);
        RecDates = $"{Fmt.D(t.Start)} TO {Fmt.D(t.End.AddDays(-1))} · {t.Days} DAY{(t.Days == 1 ? "" : "S")}";
        RecCost = $"{t.LabourHours:0} H LABOUR · {Fmt.M(t.Cost)}";
        RecSub = t.Type is TaskType.Inspection or TaskType.Milestone ? "WHOLE ASSET" : $"REF {t.Sub + 1} · {Catalog.SubsOf(t.Asset.Category)[t.Sub].Name.ToUpperInvariant()}";
        RecFacility = $"{t.Facility.Code} · {t.Facility.Name.ToUpperInvariant()}";
        bool done = t.State == TaskState.Completed;
        CanEdit = !done;
        CanStart = t.State == TaskState.Planned;
        CanComplete = t.State is TaskState.InProgress or TaskState.Planned;
        AssignIx = Store.Techs.IndexOf(t.Tech);
        PartLines = t.Parts.Select(p => new PartLine(p.Part.PartNo, p.Part.Name.ToUpperInvariant(), $"x{p.Qty}",
            done ? "ISSUED" : $"STOCK {p.Part.Stock}", !done && p.Part.Stock < p.Qty, p.Part.Location.Code)).ToList();
        PartsText = t.Parts.Count == 0 ? "NO PARTS REQUIRED" : $"{t.Parts.Count} LINE{(t.Parts.Count == 1 ? "" : "S")} · {Fmt.M(t.PartsCost)}";
        var list = Catalog.Checklists[(int)t.Type];
        var task = t;
        Checks = list.Select((c, i) => new CheckItem(c, i < t.Checks.Length && t.Checks[i], done, i, ix => Store.ToggleCheck(task, ix))).ToList();
        CheckText = $"{t.Checks.Count(c => c)} OF {t.Checks.Length} COMPLETE";
        History = t.Asset.Tasks.Where(x => x.State == TaskState.Completed && x != t).OrderByDescending(x => x.Start).Take(8)
            .Select(x => new Line4(Fmt.D(x.End), x.Id, x.Title.ToUpperInvariant(), $"{x.Tech.Name.ToUpperInvariant()} · {Fmt.M(x.Cost)}", Ink.Task(x.Type))).ToList();
        _loading = false;
    }

    [RelayCommand] void Zoom(string ix) => ZoomIx = int.Parse(ix);
    [RelayCommand] void Pan(string dir) => StartDay += (dir == "later" ? 1 : -1) * Math.Max(7, 0.5 * (_viewWidth - 178) / DayWidth);

    [RelayCommand]
    void GoToday()
    {
        double span = (_viewWidth - (_viewWidth < 560 ? 86 : 178)) / DayWidth;
        StartDay = -span * .2;
    }

    [RelayCommand]
    void Shift(string days)
    {
        if (Selected == null) return;
        Store.MoveTask(Selected, Selected.Start.AddDays(int.Parse(days)), Selected.Days);
        Main.Notice = $"{Selected.Id} RESCHEDULED TO {Fmt.D(Selected.Start)}";
    }

    [RelayCommand]
    void Stretch(string days)
    {
        if (Selected == null) return;
        Store.MoveTask(Selected, Selected.Start, Math.Max(1, Selected.Days + int.Parse(days)));
        Main.Notice = $"{Selected.Id} DURATION SET TO {Selected.Days} D";
    }

    [RelayCommand]
    void Start()
    {
        if (Selected == null) return;
        Store.SetTaskState(Selected, TaskState.InProgress);
        Main.Notice = $"{Selected.Id} STARTED";
    }

    [RelayCommand]
    void Complete()
    {
        if (Selected == null) return;
        Store.SetTaskState(Selected, TaskState.Completed);
        Main.Notice = $"{Selected.Id} COMPLETED · PARTS ISSUED · RECORD CLOSED";
    }

    [RelayCommand]
    void OpenAsset()
    {
        if (Selected != null) Main.OpenDossierCommand.Execute(Selected.Asset);
    }

    [RelayCommand]
    void AddWork(string type)
    {
        if (Selected == null) return;
        var a = Selected.Asset;
        var kind = type == "inspection" ? TaskType.Inspection : TaskType.Service;
        Store.AddTask(a, kind, 5, kind == TaskType.Inspection ? 1 : 2);
        Selected = a.Tasks.Where(t => t.Type == kind && t.State == TaskState.Planned).OrderByDescending(t => t.Id).FirstOrDefault() ?? Selected;
        Main.Notice = $"{Catalog.TaskTypeName(kind)} RAISED FOR {a.Id}";
    }

    [RelayCommand] void CloseRecord() => Selected = null;

    /// <summary>Shows one asset's row on the board (used by the dossier).</summary>
    public void Focus(Asset a)
    {
        _loading = true;
        CategoryIx = FacilityIx = TechIx = 0;
        _loading = false;
        OpenOnly = false;
        Search = a.Id;
        Main.Show(this);
        Selected = a.NextOpen ?? a.LastCompleted;
        if (Selected != null) StartDay = (Selected.Start - DataStore.Today).TotalDays - 5;
    }
}

public sealed record AssetPick(Asset Asset, string Id, string Label, IBrush Brush);

public partial class InspectionVm : WorkspaceVm
{
    public InspectionVm(MainViewModel main) : base(main) => _asset = Store.Assets[0];

    public string[] SeverityOptions { get; } = Finding.SeverityNames;

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private IReadOnlyList<AssetPick> _matches = Array.Empty<AssetPick>();
    [ObservableProperty] private AssetPick? _pick;
    [ObservableProperty] private Asset _asset;
    [ObservableProperty] private int _selectedSub;
    [ObservableProperty] private bool _exploded, _pinMode;
    [ObservableProperty] private string _pinText = "", _findingText = "";
    [ObservableProperty] private int _severityIx = 1;
    [ObservableProperty] private string _assetTitle = "", _assetDetail = "", _subTitle = "", _subCond = "", _matchText = "";
    [ObservableProperty] private IBrush _subBrush = Ink.Olive;
    [ObservableProperty] private IReadOnlyList<SubRow> _subs = Array.Empty<SubRow>();
    [ObservableProperty] private IReadOnlyList<Line4> _observations = Array.Empty<Line4>(), _serviceRecords = Array.Empty<Line4>(), _pins = Array.Empty<Line4>();
    [ObservableProperty] private IReadOnlyList<PartOffer> _parts = Array.Empty<PartOffer>();
    [ObservableProperty] private bool _noObservations, _noRecords, _noParts, _noPins;
    bool _loading;

    partial void OnSearchChanged(string value) => BuildMatches();
    partial void OnPickChanged(AssetPick? value)
    {
        if (_loading || value == null) return;
        Asset = value.Asset;
    }
    partial void OnAssetChanged(Asset value) { if (!_loading) Describe(); }
    partial void OnSelectedSubChanged(int value) { if (!_loading) Describe(); }

    public void Open(Asset a, int sub)
    {
        _loading = true;
        Search = ""; Asset = a; SelectedSub = sub;
        _loading = false;
        Main.Show(this);
    }

    public override void Refresh()
    {
        var a = Store.AssetById(Asset.Id) ?? Store.Assets[0];
        _loading = true;
        Asset = a;
        _loading = false;
        BuildMatches();
        Describe();
    }

    void BuildMatches()
    {
        string q = Search.Trim();
        var set = Store.Assets.Where(a => q.Length == 0 || a.Id.Contains(q, StringComparison.OrdinalIgnoreCase)
            || a.Model.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Model.Code.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        // with no search text, list what is on the inspection programme first
        var ordered = q.Length == 0 ? set.OrderBy(a => a.Status == AdminStatus.Inspection ? 0 : a.Findings.Count > 0 ? 1 : 2).ThenBy(a => a.Score).ToList() : set;
        _loading = true;
        Matches = ordered.Take(60).Select(a => new AssetPick(a, a.Id, $"{a.Model.Code} · GRADE {a.Grade} · {Catalog.StatusShort(a.Status)}", Ink.Status(a.Status))).ToList();
        Pick = Matches.FirstOrDefault(m => m.Asset == Asset);
        _loading = false;
        MatchText = set.Count > 60 ? $"FIRST 60 OF {set.Count}" : $"{set.Count} ASSETS";
    }

    void Describe()
    {
        var a = Asset;
        int sel = Math.Clamp(SelectedSub, 0, 7);
        var sd = Catalog.SubsOf(a.Category)[sel];
        AssetTitle = $"{a.Id} · {a.Model.Name.ToUpperInvariant()}";
        AssetDetail = $"SER {a.Serial} · {a.Facility.Code} · GRADE {a.Grade} · {Catalog.StatusName(a.Status)}";
        Subs = SubRow.For(a, sel);
        SubTitle = $"REF {sel + 1} · {sd.Name.ToUpperInvariant()}";
        SubCond = $"ASSESSED CONDITION {a.SubCond[sel]:0}%";
        SubBrush = Ink.Score(a.SubCond[sel]);
        Observations = a.Findings.Where(f => f.Sub == sel).Select(f => new Line4(Fmt.D(f.Date), Finding.SeverityNames[f.Severity], f.Text, "",
            f.Severity >= 2 ? Ink.Status(AdminStatus.AwaitingParts) : f.Severity == 1 ? Ink.Status(AdminStatus.Maintenance) : Ink.Status(AdminStatus.Inspection))).ToList();
        NoObservations = Observations.Count == 0;
        ServiceRecords = a.Tasks.Where(t => t.Sub == sel && t.Type is not (TaskType.Inspection or TaskType.Milestone)).OrderByDescending(t => t.Start)
            .Select(t => new Line4(Fmt.D(t.Start), t.Id, t.Title.ToUpperInvariant(), $"{Catalog.TaskStateName(t.State)} · {t.Tech.Name.ToUpperInvariant()}", Ink.Task(t.Type))).ToList();
        NoRecords = ServiceRecords.Count == 0;
        Parts = Store.Parts.Where(p => p.Sub == sd.Kind && p.Fits(a.Category)).Select(p => new PartOffer(this, p)).ToList();
        NoParts = Parts.Count == 0;
        Pins = a.Pins.Select((p, i) => new Line4($"N{i + 1}", p.Text, $"X {p.X:0.00} · Y {p.Y:0.00}", i.ToString())).ToList();
        NoPins = Pins.Count == 0;
        if (!_loading)
        {
            _loading = true;
            Pick = Matches.FirstOrDefault(m => m.Asset == a);
            _loading = false;
        }
        Revision++;
    }

    [RelayCommand] void SelectSub(SubRow r) => SelectedSub = r.Index;
    [RelayCommand] void ViewMode(string mode) => Exploded = mode == "exploded";
    [RelayCommand] void ToggleAnnotate() => PinMode = !PinMode;

    [RelayCommand]
    void Step(string dir)
    {
        if (Matches.Count == 0) return;
        int ix = Matches.ToList().FindIndex(m => m.Asset == Asset);
        Asset = Matches[(Math.Max(0, ix) + (dir == "next" ? 1 : -1) + Matches.Count) % Matches.Count].Asset;
    }

    [RelayCommand]
    void PlacePin(Point at)
    {
        string text = string.IsNullOrWhiteSpace(PinText) ? $"Check {Catalog.SubsOf(Asset.Category)[Math.Clamp(SelectedSub, 0, 7)].Name.ToLowerInvariant()}" : PinText.Trim();
        Store.AddPin(Asset, Math.Round(at.X, 3), Math.Round(at.Y, 3), text);
        PinText = "";
        PinMode = false;
        Main.Notice = $"ANNOTATION ATTACHED TO {Asset.Id} DRAWING";
    }

    [RelayCommand]
    void RemovePin(Line4 pin)
    {
        Store.RemovePin(Asset, int.Parse(pin.D));
        Main.Notice = "ANNOTATION REMOVED";
    }

    [RelayCommand]
    void RecordFinding()
    {
        if (string.IsNullOrWhiteSpace(FindingText)) return;
        Store.AddFinding(Asset, Math.Clamp(SelectedSub, 0, 7), SeverityIx, FindingText.Trim());
        Main.Notice = SeverityIx >= 2 ? $"FINDING RECORDED · CORRECTIVE REPAIR RAISED FOR {Asset.Id}" : $"FINDING RECORDED AGAINST {Asset.Id}";
        FindingText = "";
    }

    [RelayCommand] void OpenDossier() => Main.OpenDossierCommand.Execute(Asset);

    public void Raise(Part p)
    {
        int qty = Math.Max(p.Reorder * 2 - p.Stock, p.Reorder);
        Store.RaiseRequest(p, qty);
        Main.Notice = $"PURCHASE REQUEST RAISED · {p.PartNo} x{qty}";
    }
}

public partial class PartOffer : ObservableObject
{
    readonly InspectionVm _owner;
    public PartOffer(InspectionVm owner, Part p) { _owner = owner; Part = p; }
    public Part Part { get; }
    public PartKind Kind => Part.Kind;
    public string PartNo => Part.PartNo;
    public string Name => Part.Name.ToUpperInvariant();
    public string Stock => $"STOCK {Part.Stock} · REORDER AT {Part.Reorder} · {Part.Location.Code}";
    public string Cost => Fmt.M(Part.UnitCost);
    public bool Low => Part.Stock <= Part.Reorder;
    [RelayCommand] void Raise() => _owner.Raise(Part);
}
