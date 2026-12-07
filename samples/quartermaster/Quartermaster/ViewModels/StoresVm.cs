using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quartermaster.Controls;
using Quartermaster.Drawing;
using Quartermaster.Models;

namespace Quartermaster.ViewModels;

public sealed class PartRow
{
    public PartRow(Part p) => Part = p;
    public Part Part { get; }
    public PartKind Kind => Part.Kind;
    public string PartNo => Part.PartNo;
    public string Name => Part.Name.ToUpperInvariant();
    public string StockText => $"{Part.Stock}";
    public string ReorderText => $"REORDER AT {Part.Reorder}";
    public bool Low => Part.Stock <= Part.Reorder;
    public IBrush StockBrush => Part.Stock == 0 ? Ink.Status(AdminStatus.AwaitingParts) : Low ? Ink.Status(AdminStatus.Maintenance) : Ink.Status(AdminStatus.Available);
    public string Location => Part.Location.Code;
    public string Detail => $"{Part.Supplier.Name.ToUpperInvariant()} · {Fmt.M(Part.UnitCost)}";
}

public partial class WarehouseVm : WorkspaceVm
{
    public WarehouseVm(MainViewModel main) : base(main) =>
        KindOptions = new[] { "ALL PART TYPES" }.Concat(Enum.GetValues<PartKind>().Select(k => k.ToString().ToUpperInvariant())).ToArray();

    public string[] KindOptions { get; }
    public IReadOnlyList<StorageLocation> Locations => Store.Locations;

    [ObservableProperty] private int _overlayIx;
    [ObservableProperty] private StorageLocation? _selectedLocation;
    [ObservableProperty] private StorageLocation? _marked;
    [ObservableProperty] private string _locTitle = "", _locZone = "", _locHolds = "", _locCapacity = "", _locClimate = "", _locNote = "";
    [ObservableProperty] private double _locOccupancy;
    [ObservableProperty] private bool _hasLocation, _hasOccupant, _climateWatch, _noContents, _noMoves;
    [ObservableProperty] private IReadOnlyList<Line4> _contents = Array.Empty<Line4>(), _locMoves = Array.Empty<Line4>();

    [ObservableProperty] private string _partSearch = "";
    [ObservableProperty] private int _kindIx;
    [ObservableProperty] private bool _lowOnly;
    [ObservableProperty] private IReadOnlyList<PartRow> _partRows = Array.Empty<PartRow>();
    [ObservableProperty] private PartRow? _selectedPart;
    [ObservableProperty] private bool _hasPart;
    [ObservableProperty] private string _partTitle = "", _partDetail = "", _partStock = "", _partFits = "", _partSummary = "";
    [ObservableProperty] private PartKind _partKind;
    [ObservableProperty] private int _raiseQty = 10;
    [ObservableProperty] private IReadOnlyList<Line4> _replen = Array.Empty<Line4>();
    [ObservableProperty] private bool _noReplen;
    bool _loading;

    public bool IsOccupancy => OverlayIx == 0;
    public bool IsCategory => OverlayIx == 1;
    public bool IsConditions => OverlayIx == 2;

    partial void OnOverlayIxChanged(int value)
    {
        OnPropertyChanged(nameof(IsOccupancy)); OnPropertyChanged(nameof(IsCategory)); OnPropertyChanged(nameof(IsConditions));
    }
    partial void OnSelectedLocationChanged(StorageLocation? value) => DescribeLocation();
    partial void OnPartSearchChanged(string value) => BuildParts();
    partial void OnKindIxChanged(int value) => BuildParts();
    partial void OnLowOnlyChanged(bool value) => BuildParts();
    partial void OnSelectedPartChanged(PartRow? value)
    {
        if (_loading) return;
        if (value != null) RaiseQty = Math.Max(value.Part.Reorder, value.Part.Reorder * 2 - value.Part.Stock);
        DescribePart();
    }

    public override void Refresh()
    {
        OnPropertyChanged(nameof(Locations));
        string? code = SelectedLocation?.Code, part = SelectedPart?.PartNo;
        _loading = true;
        SelectedLocation = Store.Locations.FirstOrDefault(l => l.Code == code) ?? Store.Locations[0];
        BuildParts();
        SelectedPart = PartRows.FirstOrDefault(p => p.PartNo == part);
        _loading = false;
        DescribeLocation();
        DescribePart();
        Revision++;
    }

    void BuildParts()
    {
        string q = PartSearch.Trim();
        var set = Store.Parts.Where(p => (KindIx == 0 || (int)p.Kind == KindIx - 1) && (!LowOnly || p.Stock <= p.Reorder)
            && (q.Length == 0 || p.PartNo.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || p.Supplier.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || p.Location.Code.Contains(q, StringComparison.OrdinalIgnoreCase)));
        string? keep = SelectedPart?.PartNo;
        bool was = _loading;
        _loading = true;
        PartRows = set.OrderBy(p => p.PartNo).Select(p => new PartRow(p)).ToList();
        SelectedPart = PartRows.FirstOrDefault(p => p.PartNo == keep);
        _loading = was;
        PartSummary = $"{PartRows.Count} OF {Store.Parts.Count} PART NUMBERS · {Store.Parts.Count(p => p.Stock <= p.Reorder)} AT OR BELOW REORDER";
        if (!was) DescribePart();
    }

    void DescribeLocation()
    {
        var l = SelectedLocation;
        HasLocation = l != null;
        if (l == null) return;
        LocTitle = $"{l.Code} · {l.Kind.ToString().ToUpperInvariant()}";
        LocZone = l.Zone; LocHolds = l.Holds;
        LocOccupancy = l.Occupancy * 100;
        LocCapacity = l.Kind switch
        {
            LocKind.Bay => l.Occupant != null ? "BAY OCCUPIED" : "BAY VACANT",
            LocKind.Dock => l.DockNote != null ? "DOCK IN USE" : "DOCK CLEAR",
            _ => $"{l.Used:0.0} OF {l.Capacity:0} STOWAGE UNITS · {l.Occupancy * 100:0}%",
        };
        LocClimate = $"{l.TempC:0.0} C · {l.Humidity:0}% RH" + (l.ConditionWatch ? " · OUTSIDE STORAGE LIMITS" : " · WITHIN LIMITS");
        ClimateWatch = l.ConditionWatch;
        HasOccupant = l.Occupant != null;
        LocNote = l.Occupant != null ? $"{l.Occupant.Id} · {l.Occupant.Model.Name.ToUpperInvariant()} · {Catalog.StatusName(l.Occupant.Status)}" : l.DockNote?.ToUpperInvariant() ?? "";
        Contents = l.Parts.OrderByDescending(p => p.Stock * p.Volume).Select(p => new Line4(p.PartNo, p.Name.ToUpperInvariant(), $"QTY {p.Stock}", $"{p.Stock * p.Volume:0.0} SU",
            p.Stock <= p.Reorder ? Ink.Status(AdminStatus.Maintenance) : Ink.Status(AdminStatus.Available))).ToList();
        NoContents = Contents.Count == 0 && l.Kind is not (LocKind.Bay or LocKind.Dock);
        var parts = new HashSet<Part>(l.Parts);
        LocMoves = Store.Moves.Where(m => parts.Contains(m.Part)).Take(14)
            .Select(m => new Line4(Fmt.D(m.Date), m.Kind, $"{m.Part.PartNo} · {(m.Qty > 0 ? "+" : "")}{m.Qty}", m.Ref, m.Qty > 0 ? Ink.Status(AdminStatus.Available) : Ink.Status(AdminStatus.Inspection))).ToList();
        NoMoves = LocMoves.Count == 0;
    }

    void DescribePart()
    {
        var p = SelectedPart?.Part;
        HasPart = p != null;
        Marked = p?.Location;
        if (p == null) return;
        PartKind = p.Kind;
        PartTitle = $"{p.PartNo} · {p.Name.ToUpperInvariant()}";
        PartDetail = $"{p.Supplier.Name.ToUpperInvariant()} · LEAD {p.Supplier.LeadDays} D · {Fmt.M(p.UnitCost)} EACH";
        PartStock = $"STOCK {p.Stock} · REORDER AT {p.Reorder} · STOWED AT {p.Location.Code}";
        PartFits = "FITS " + string.Join(", ", Catalog.Categories.Where(p.Fits).Select(Catalog.CatShort));
        Replen = p.Replen.Take(8).Select(r => new Line4(Fmt.D(r.Date), r.Ref, $"QTY {r.Qty}", r.State.ToUpperInvariant(),
            r.State == "RECEIVED" ? Ink.Status(AdminStatus.Available) : Ink.Status(AdminStatus.Maintenance))).ToList();
        NoReplen = Replen.Count == 0;
    }

    [RelayCommand] void Overlay(string ix) => OverlayIx = int.Parse(ix);
    [RelayCommand] void Qty(string d) => RaiseQty = Math.Clamp(RaiseQty + int.Parse(d), 1, 500);

    [RelayCommand]
    void Locate()
    {
        if (SelectedPart != null) SelectedLocation = SelectedPart.Part.Location;
    }

    [RelayCommand]
    void RaiseRequest()
    {
        var p = SelectedPart?.Part;
        if (p == null) return;
        Store.RaiseRequest(p, RaiseQty);
        Main.Notice = $"PURCHASE REQUEST RAISED · {p.PartNo} x{RaiseQty}";
    }

    [RelayCommand]
    void OpenOccupant()
    {
        if (SelectedLocation?.Occupant != null) Main.OpenDossierCommand.Execute(SelectedLocation.Occupant);
    }

    [RelayCommand]
    void ShowPart(Line4 line)
    {
        PartSearch = ""; KindIx = 0; LowOnly = false;
        SelectedPart = PartRows.FirstOrDefault(p => p.PartNo == line.A);
    }
}

public sealed record PrRow(PurchaseRequest Pr, string Id, string Supplier, string Total, string State, IBrush Brush, string Date);

public partial class PrLineRow : ObservableObject
{
    public required string No { get; init; }
    public required string PartNo { get; init; }
    public required string Name { get; init; }
    public required string Qty { get; init; }
    public required string Unit { get; init; }
    public required string Total { get; init; }
    public required string Detail { get; init; }
    public PartKind Kind { get; init; }
    [ObservableProperty] private bool _isOpen;
    [RelayCommand] void Toggle() => IsOpen = !IsOpen;
}

public sealed record PrAct(string Key, string Label, bool Primary);
public sealed record DeliveryRow(PurchaseRequest Pr, string Id, string Supplier, string Eta, string Due, IBrush Brush, IReadOnlyList<TimelineStep> Steps, string NextLabel, string NextKey);
public sealed record SupplierRow(Supplier S, string Id, string Name, string Place, string OnTime);

public partial class ProcurementVm : WorkspaceVm
{
    public ProcurementVm(MainViewModel main) : base(main) { }

    public string[] StateOptions { get; } = { "ALL REQUESTS", "PENDING APPROVAL", "APPROVED", "ORDER PLACED", "IN TRANSIT", "DELIVERED", "REJECTED" };

    [ObservableProperty] private int _tabIx;
    [ObservableProperty] private int _stateIx;
    [ObservableProperty] private IReadOnlyList<PrRow> _requests = Array.Empty<PrRow>();
    [ObservableProperty] private PrRow? _selectedRequest;
    [ObservableProperty] private bool _hasRequest, _isRejected;
    [ObservableProperty] private string _docId = "", _docDate = "", _docSupplier = "", _docSupplierDetail = "", _docRequester = "", _docJustification = "", _docTotal = "", _docState = "";
    [ObservableProperty] private string _sign1 = "", _sign2 = "", _sign1State = "", _sign2State = "";
    [ObservableProperty] private bool _sign1Done, _sign2Done;
    [ObservableProperty] private IBrush _docBrush = Ink.Olive;
    [ObservableProperty] private IReadOnlyList<PrLineRow> _lines = Array.Empty<PrLineRow>();
    [ObservableProperty] private IReadOnlyList<TimelineStep> _steps = Array.Empty<TimelineStep>();
    [ObservableProperty] private IReadOnlyList<PrAct> _actions = Array.Empty<PrAct>();
    [ObservableProperty] private string _requestSummary = "";

    [ObservableProperty] private IReadOnlyList<SupplierRow> _suppliers = Array.Empty<SupplierRow>();
    [ObservableProperty] private SupplierRow? _selectedSupplier;
    [ObservableProperty] private bool _hasSupplier;
    [ObservableProperty] private string _supName = "", _supPlace = "", _supSpeciality = "", _supContact = "", _supContract = "", _supLead = "", _supOnTime = "", _supSpend = "";
    [ObservableProperty] private double _supOnTimeValue;
    [ObservableProperty] private IReadOnlyList<Line4> _supParts = Array.Empty<Line4>(), _supRequests = Array.Empty<Line4>();

    [ObservableProperty] private IReadOnlyList<DeliveryRow> _deliveries = Array.Empty<DeliveryRow>();
    [ObservableProperty] private bool _noDeliveries;
    [ObservableProperty] private IReadOnlyList<MonthPoint> _spend = Array.Empty<MonthPoint>();
    [ObservableProperty] private IReadOnlyList<Line4> _supplierSpend = Array.Empty<Line4>();
    [ObservableProperty] private string _spendTotal = "", _spendOpen = "";
    bool _loading;

    public bool IsRequests => TabIx == 0;
    public bool IsSuppliers => TabIx == 1;
    public bool IsDeliveries => TabIx == 2;
    public bool IsExpenditure => TabIx == 3;

    partial void OnTabIxChanged(int value)
    {
        OnPropertyChanged(nameof(IsRequests)); OnPropertyChanged(nameof(IsSuppliers));
        OnPropertyChanged(nameof(IsDeliveries)); OnPropertyChanged(nameof(IsExpenditure));
    }
    partial void OnStateIxChanged(int value) => Refresh();
    partial void OnSelectedRequestChanged(PrRow? value) { if (!_loading) DescribeRequest(); }
    partial void OnSelectedSupplierChanged(SupplierRow? value) { if (!_loading) DescribeSupplier(); }

    static IBrush StateBrush(PrState s) => s switch
    {
        PrState.Submitted => Ink.Status(AdminStatus.Maintenance), PrState.Rejected => Ink.Status(AdminStatus.AwaitingParts),
        PrState.Delivered => Ink.Status(AdminStatus.Available), PrState.Approved => Ink.OliveLight, _ => Ink.Status(AdminStatus.Inspection),
    };

    static IReadOnlyList<TimelineStep> StepsOf(PurchaseRequest pr)
    {
        int at = pr.State switch { PrState.Submitted => 0, PrState.Approved => 1, PrState.Ordered => 2, PrState.InTransit => 3, PrState.Delivered => 4, _ => 0 };
        bool rej = pr.State == PrState.Rejected;
        return new[]
        {
            new TimelineStep("RAISED", Fmt.D(pr.Raised), true, at == 0 && !rej),
            new TimelineStep(rej ? "REJECTED" : "APPROVED", rej ? "RETURNED" : Fmt.D(pr.ApprovedOn), at >= 1, at == 1 || rej),
            new TimelineStep("ORDERED", Fmt.D(pr.OrderedOn), at >= 2, at == 2),
            new TimelineStep("DISPATCHED", Fmt.D(pr.DispatchedOn), at >= 3, at == 3),
            new TimelineStep("RECEIVED", pr.ReceivedOn != null ? Fmt.D(pr.ReceivedOn) : rej ? "--" : "ETA " + Fmt.D(pr.Eta), at >= 4, false),
        };
    }

    public override void Refresh()
    {
        string? id = SelectedRequest?.Id, sup = SelectedSupplier?.Id;
        _loading = true;
        Requests = Store.Requests.Where(r => StateIx == 0 || (int)r.State == StateIx - 1).OrderByDescending(r => r.Raised).ThenByDescending(r => r.Id)
            .Select(r => new PrRow(r, r.Id, r.Supplier.Name.ToUpperInvariant(), Fmt.M(r.Total), Catalog.PrStateName(r.State), StateBrush(r.State), Fmt.D(r.Raised))).ToList();
        SelectedRequest = Requests.FirstOrDefault(r => r.Id == id) ?? Requests.FirstOrDefault();
        Suppliers = Store.Suppliers.Select(s => new SupplierRow(s, s.Id, s.Name.ToUpperInvariant(), $"{s.City}, {s.Country}".ToUpperInvariant(), $"{s.OnTimePct}%")).ToList();
        SelectedSupplier = Suppliers.FirstOrDefault(s => s.Id == sup) ?? Suppliers.FirstOrDefault();
        _loading = false;
        RequestSummary = $"{Requests.Count} REQUESTS · {Store.Requests.Count(r => r.State == PrState.Submitted)} PENDING APPROVAL";
        DescribeRequest();
        DescribeSupplier();

        Deliveries = Store.Requests.Where(r => r.Outstanding).OrderBy(r => r.Eta).Select(r =>
        {
            int d = (int)(r.Eta - DataStore.Today).TotalDays;
            return new DeliveryRow(r, r.Id, r.Supplier.Name.ToUpperInvariant(), "ETA " + Fmt.D(r.Eta), d < 0 ? $"{-d} D OVERDUE" : d == 0 ? "DUE TODAY" : $"DUE IN {d} D",
                d < 0 ? Ink.Status(AdminStatus.AwaitingParts) : Ink.Status(AdminStatus.Inspection), StepsOf(r),
                r.State == PrState.Ordered ? "CONFIRM DISPATCH" : "BOOK RECEIPT", r.State == PrState.Ordered ? "dispatch" : "receive");
        }).ToList();
        NoDeliveries = Deliveries.Count == 0;

        var sp = Store.MonthlySpend();
        Spend = sp.Select((v, i) => new MonthPoint(DataStore.MonthLabels[i], Math.Round(v, 1), 0)).ToList();
        var live = Store.Requests.Where(r => r.State != PrState.Rejected && r.Raised.Year == 2026).ToList();
        double total = Math.Max(1, live.Sum(r => r.Total));
        SpendTotal = Fmt.M(live.Sum(r => r.Total));
        SpendOpen = Fmt.M(Store.Requests.Where(r => r.Outstanding || r.State is PrState.Approved or PrState.Submitted).Sum(r => r.Total));
        SupplierSpend = live.GroupBy(r => r.Supplier).OrderByDescending(g => g.Sum(r => r.Total))
            .Select(g => new Line4(g.Key.Name.ToUpperInvariant(), $"{g.Count()} REQUEST{(g.Count() == 1 ? "" : "S")}", Fmt.M(g.Sum(r => r.Total)), $"{100 * g.Sum(r => r.Total) / total:0.0}%")).ToList();
        Revision++;
    }

    void DescribeRequest()
    {
        var pr = SelectedRequest?.Pr;
        HasRequest = pr != null;
        if (pr == null) return;
        DocId = pr.Id; DocDate = Fmt.D(pr.Raised);
        DocSupplier = pr.Supplier.Name.ToUpperInvariant();
        DocSupplierDetail = $"{pr.Supplier.City}, {pr.Supplier.Country} · {pr.Supplier.Contract}".ToUpperInvariant();
        DocRequester = pr.Requester.ToUpperInvariant(); DocJustification = pr.Justification;
        DocTotal = Fmt.M(pr.Total); DocState = Catalog.PrStateName(pr.State); DocBrush = StateBrush(pr.State);
        IsRejected = pr.State == PrState.Rejected;
        bool s1 = pr.Stage >= 1 || pr.State is not (PrState.Submitted or PrState.Rejected), s2 = pr.Stage >= 2 || pr.State is not (PrState.Submitted or PrState.Rejected);
        Sign1Done = s1; Sign2Done = s2;
        Sign1 = "SUPPLY OFFICER"; Sign2 = "FINANCE CONTROLLER";
        Sign1State = IsRejected ? "RETURNED" : s1 ? "APPROVED · MAJ R. ELLWOOD" : "AWAITING SIGNATURE";
        Sign2State = IsRejected ? "RETURNED" : s2 ? "APPROVED · C. ABERNATHY" : s1 ? "AWAITING SIGNATURE" : "NOT YET PRESENTED";
        Lines = pr.Lines.Select((l, i) => new PrLineRow
        {
            No = $"{i + 1:D2}", PartNo = l.Part.PartNo, Name = l.Part.Name.ToUpperInvariant(), Qty = l.Qty.ToString(), Unit = Fmt.M(l.UnitCost), Total = Fmt.M(l.Total), Kind = l.Part.Kind,
            Detail = $"STOCK {l.Part.Stock} · REORDER AT {l.Part.Reorder} · STOWED AT {l.Part.Location.Code} · FITS {string.Join(", ", Catalog.Categories.Where(l.Part.Fits).Select(Catalog.CatShort))}"
        }).ToList();
        Steps = StepsOf(pr);
        Actions = pr.State switch
        {
            PrState.Submitted => new[] { new PrAct("approve", pr.Stage == 0 ? "APPROVE · SUPPLY OFFICER" : "APPROVE · FINANCE", true), new PrAct("reject", "REJECT", false) },
            PrState.Rejected => new[] { new PrAct("resubmit", "RESUBMIT FOR APPROVAL", true) },
            PrState.Approved => new[] { new PrAct("order", "PLACE ORDER", true) },
            PrState.Ordered => new[] { new PrAct("dispatch", "CONFIRM DISPATCH", true) },
            PrState.InTransit => new[] { new PrAct("receive", "BOOK GOODS RECEIPT", true) },
            _ => Array.Empty<PrAct>(),
        };
    }

    void DescribeSupplier()
    {
        var s = SelectedSupplier?.S;
        HasSupplier = s != null;
        if (s == null) return;
        SupName = s.Name.ToUpperInvariant(); SupPlace = $"{s.City}, {s.Country}".ToUpperInvariant(); SupSpeciality = s.Speciality.ToUpperInvariant();
        SupContact = s.Contact.ToUpperInvariant(); SupContract = s.Contract.ToUpperInvariant(); SupLead = $"{s.LeadDays} DAYS";
        SupOnTime = $"{s.OnTimePct}%"; SupOnTimeValue = s.OnTimePct;
        var reqs = Store.Requests.Where(r => r.Supplier == s).ToList();
        SupSpend = $"{Fmt.M(reqs.Where(r => r.State != PrState.Rejected).Sum(r => r.Total))} · {reqs.Count} REQUEST{(reqs.Count == 1 ? "" : "S")}";
        SupParts = Store.Parts.Where(p => p.Supplier == s).Select(p => new Line4(p.PartNo, p.Name.ToUpperInvariant(), $"STOCK {p.Stock}", Fmt.M(p.UnitCost),
            p.Stock <= p.Reorder ? Ink.Status(AdminStatus.Maintenance) : Ink.Status(AdminStatus.Available))).ToList();
        SupRequests = reqs.OrderByDescending(r => r.Raised).Take(10).Select(r => new Line4(r.Id, Fmt.D(r.Raised), Catalog.PrStateName(r.State), Fmt.M(r.Total), StateBrush(r.State))).ToList();
    }

    [RelayCommand] void Tab(string ix) => TabIx = int.Parse(ix);

    [RelayCommand]
    void Act(PrAct a)
    {
        var pr = SelectedRequest?.Pr;
        if (pr == null) return;
        Store.PrAction(pr, a.Key);
        Main.Notice = $"{pr.Id} · {Catalog.PrStateName(pr.State)}";
    }

    [RelayCommand]
    void Advance(DeliveryRow d)
    {
        Store.PrAction(d.Pr, d.NextKey);
        Main.Notice = d.NextKey == "receive" ? $"{d.Id} RECEIVED · STOCK UPDATED" : $"{d.Id} DISPATCH CONFIRMED";
    }

    [RelayCommand]
    void OpenRequest(Line4 line)
    {
        StateIx = 0;
        SelectedRequest = Requests.FirstOrDefault(r => r.Id == line.A);
        TabIx = 0;
    }

    [RelayCommand]
    void ShowDelivery(DeliveryRow d)
    {
        StateIx = 0;
        SelectedRequest = Requests.FirstOrDefault(r => r.Id == d.Id);
        TabIx = 0;
    }
}

public sealed record TechRow(Technician T, string Id, string Name, string Trade, string Facility, string State, IBrush Brush, string Load);

public partial class CertRow : ObservableObject
{
    readonly Action<int> _renew;
    public CertRow(Cert c, int index, Action<int> renew)
    {
        _renew = renew; Index = index; Name = c.Name.ToUpperInvariant();
        int d = (int)(c.Expiry - DataStore.Today).TotalDays;
        Expiry = Fmt.D(c.Expiry);
        State = d < 0 ? $"EXPIRED {-d} D AGO" : d <= 60 ? $"EXPIRES IN {d} D" : "CURRENT";
        Brush = d < 0 ? Ink.Status(AdminStatus.AwaitingParts) : d <= 60 ? Ink.Status(AdminStatus.Maintenance) : Ink.Status(AdminStatus.Available);
        CanRenew = d <= 60;
    }
    public int Index { get; }
    public string Name { get; }
    public string Expiry { get; }
    public string State { get; }
    public IBrush Brush { get; }
    public bool CanRenew { get; }
    [RelayCommand] void Renew() => _renew(Index);
}

public partial class PersonnelVm : WorkspaceVm
{
    public PersonnelVm(MainViewModel main) : base(main) =>
        FacilityOptions = new[] { "ALL WORKSHOPS" }.Concat(Store.Facilities.Where(f => f.Maintenance).Select(f => $"{f.Code} · {f.Name.ToUpperInvariant()}")).ToArray();

    public string[] FacilityOptions { get; }
    [ObservableProperty] private int _facilityIx;
    [ObservableProperty] private IReadOnlyList<TechRow> _roster = Array.Empty<TechRow>();
    [ObservableProperty] private TechRow? _selected;
    [ObservableProperty] private bool _hasSelected, _onLeave;
    [ObservableProperty] private string _name = "", _detail = "", _dutyText = "", _leaveLabel = "", _loadText = "", _summary = "";
    [ObservableProperty] private double _loadValue;
    [ObservableProperty] private IReadOnlyList<CertRow> _certs = Array.Empty<CertRow>();
    [ObservableProperty] private IReadOnlyList<Line4> _work = Array.Empty<Line4>();
    [ObservableProperty] private bool _noWork;
    bool _loading;

    partial void OnFacilityIxChanged(int value) => Refresh();
    partial void OnSelectedChanged(TechRow? value) { if (!_loading) Describe(); }

    static double Hours(DataStore s, Technician t) =>
        s.Tasks.Where(x => x.Tech == t && x.State != TaskState.Completed && x.Start <= DataStore.Today.AddDays(30)).Sum(x => x.LabourHours);

    public override void Refresh()
    {
        string? id = Selected?.Id;
        var shops = Store.Facilities.Where(f => f.Maintenance).ToList();
        _loading = true;
        Roster = Store.Techs.Where(t => FacilityIx == 0 || t.Facility == shops[FacilityIx - 1]).Select(t =>
        {
            bool lapsed = t.Certs.Any(c => c.Expiry < DataStore.Today);
            return new TechRow(t, t.Id, t.Name.ToUpperInvariant(), t.Trade.ToUpperInvariant(), t.Facility.Code, t.OnLeave ? "ON LEAVE" : lapsed ? "CERT LAPSED" : "ON DUTY",
                t.OnLeave ? Ink.Faint : lapsed ? Ink.Status(AdminStatus.AwaitingParts) : Ink.Status(AdminStatus.Available), $"{Hours(Store, t):0} H");
        }).ToList();
        Selected = Roster.FirstOrDefault(r => r.Id == id) ?? Roster.FirstOrDefault();
        _loading = false;
        Summary = $"{Roster.Count} PERSONNEL · {Roster.Count(r => r.T.OnLeave)} ON LEAVE";
        Describe();
        Revision++;
    }

    void Describe()
    {
        var t = Selected?.T;
        HasSelected = t != null;
        if (t == null) return;
        Name = t.Name.ToUpperInvariant();
        Detail = $"{t.Id} · {t.Trade.ToUpperInvariant()} · {t.Grade.ToUpperInvariant()} · {t.Facility.Code} {t.Facility.Name.ToUpperInvariant()}";
        OnLeave = t.OnLeave;
        DutyText = t.OnLeave ? "ON LEAVE · NOT AVAILABLE FOR ASSIGNMENT" : "ON DUTY";
        LeaveLabel = t.OnLeave ? "RETURN TO DUTY" : "RECORD LEAVE";
        double h = Hours(Store, t);
        LoadValue = Math.Min(100, h / 1.6);
        LoadText = $"{h:0} H ASSIGNED IN NEXT 30 DAYS · {h / 1.6:0}% OF 160 H";
        var tech = t;
        Certs = t.Certs.Select((c, i) => new CertRow(c, i, ix =>
        {
            Store.RenewCert(tech, ix);
            Main.Notice = $"CERTIFICATION RENEWED · {tech.Name.ToUpperInvariant()}";
        })).ToList();
        Work = Store.Tasks.Where(x => x.Tech == t && x.State != TaskState.Completed).OrderBy(x => x.Start).Take(14)
            .Select(x => new Line4(Fmt.D(x.Start), x.Id, $"{x.Asset.Id} · {x.Title.ToUpperInvariant()}", Catalog.TaskStateName(x.State), Ink.Task(x.Type))).ToList();
        NoWork = Work.Count == 0;
    }

    [RelayCommand]
    void ToggleLeave()
    {
        var t = Selected?.T;
        if (t == null) return;
        Store.SetLeave(t, !t.OnLeave);
        Main.Notice = $"{t.Name.ToUpperInvariant()} · {(t.OnLeave ? "LEAVE RECORDED" : "RETURNED TO DUTY")}";
    }

    [RelayCommand]
    void OpenWork(Line4 line)
    {
        var task = Store.Tasks.FirstOrDefault(x => x.Id == line.B);
        if (task != null) Main.Maintenance.Focus(task.Asset);
    }
}
