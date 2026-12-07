using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quartermaster.Controls;
using Quartermaster.Models;

namespace Quartermaster.ViewModels;

public partial class AnalysisVm : WorkspaceVm
{
    public AnalysisVm(MainViewModel main) : base(main) =>
        CategoryOptions = Catalog.Categories.Select(Catalog.CatName).ToArray();

    public string[] CategoryOptions { get; }
    [ObservableProperty] private int _catA, _catB = 2;
    [ObservableProperty] private int _rangeStart, _rangeEnd = 11, _cursorMonth = 10;
    [ObservableProperty] private IReadOnlyList<MonthPoint> _lifecycle = Array.Empty<MonthPoint>(), _cost = Array.Empty<MonthPoint>(),
        _turnover = Array.Empty<MonthPoint>(), _completion = Array.Empty<MonthPoint>();
    [ObservableProperty] private IReadOnlyList<double> _stripValues = Array.Empty<double>();
    [ObservableProperty] private string _nameA = "", _nameB = "", _rangeText = "", _cursorText = "";
    [ObservableProperty] private IReadOnlyList<KV> _readout = Array.Empty<KV>();
    [ObservableProperty] private int _cursorIx;

    partial void OnCatAChanged(int value) => Refresh();
    partial void OnCatBChanged(int value) => Refresh();
    partial void OnRangeStartChanged(int value) => Refresh();
    partial void OnRangeEndChanged(int value) => Refresh();
    partial void OnCursorMonthChanged(int value) => Point();

    double[] _condA = new double[12], _condB = new double[12], _costA = new double[12], _costB = new double[12],
        _issued = new double[12], _received = new double[12], _done = new double[12], _onTime = new double[12];

    public override void Refresh()
    {
        var a = Catalog.Categories[Math.Clamp(CatA, 0, 6)];
        var b = Catalog.Categories[Math.Clamp(CatB, 0, 6)];
        NameA = Catalog.CatShort(a); NameB = Catalog.CatShort(b);
        _condA = Store.MonthlyCondition(a); _condB = Store.MonthlyCondition(b);
        _costA = Store.MonthlyCost(a); _costB = Store.MonthlyCost(b);
        (_issued, _received) = Store.MonthlyTurnover();
        (_done, _onTime) = Store.MonthlyCompletion(null);
        int s = Math.Clamp(RangeStart, 0, 10), e = Math.Clamp(RangeEnd, s + 1, 11);
        List<MonthPoint> Slice(double[] x, double[] y) =>
            Enumerable.Range(s, e - s + 1).Select(m => new MonthPoint(DataStore.MonthLabels[m], Math.Round(x[m], 1), Math.Round(y[m], 1))).ToList();
        Lifecycle = Slice(_condA, _condB);
        Cost = Slice(_costA, _costB);
        Turnover = Slice(_issued, _received);
        Completion = Slice(_done, _onTime);
        StripValues = Store.MonthlyCost(null);
        RangeText = $"{DataStore.MonthLabels[s]} TO {DataStore.MonthLabels[e]} 2026 · {e - s + 1} MONTHS";
        Point();
        Revision++;
    }

    void Point()
    {
        int m = Math.Clamp(CursorMonth, 0, 11);
        CursorIx = Math.Clamp(m - RangeStart, 0, Math.Max(0, RangeEnd - RangeStart));
        CursorText = $"INSPECTION CURSOR · {DataStore.MonthLabels[m]} 2026";
        Readout = new List<KV>
        {
            new($"CONDITION INDEX · {NameA}", $"{_condA[m]:0.0}"), new($"CONDITION INDEX · {NameB}", $"{_condB[m]:0.0}"),
            new($"MAINTENANCE SPEND · {NameA}", $"EUR {_costA[m]:0.0} K"), new($"MAINTENANCE SPEND · {NameB}", $"EUR {_costB[m]:0.0} K"),
            new("PARTS ISSUED", $"{_issued[m]:0} UNITS"), new("PARTS RECEIVED", $"{_received[m]:0} UNITS"),
            new("WORK ORDERS COMPLETED", $"{_done[m]:0}"), new("COMPLETED ON TIME", $"{_onTime[m]:0.0}%"),
        };
    }

    [RelayCommand]
    void Preset(string name)
    {
        (int s, int e) = name switch { "h1" => (0, 5), "h2" => (6, 11), "q4" => (9, 11), _ => (0, 11) };
        // widen first, then narrow, so the range is never momentarily inverted
        RangeStart = Math.Min(RangeStart, s); RangeEnd = e; RangeStart = s;
        CursorMonth = Math.Clamp(CursorMonth, s, e);
    }

    [RelayCommand]
    void Swap() => (CatA, CatB) = (CatB, CatA);
}

public partial class ReportsVm : WorkspaceVm
{
    public ReportsVm(MainViewModel main) : base(main)
    {
        FacilityOptions = new[] { "ALL FACILITIES" }.Concat(Store.Facilities.Select(f => $"{f.Code} · {f.Name.ToUpperInvariant()}")).ToArray();
        CategoryOptions = new[] { "ALL CATEGORIES" }.Concat(Catalog.Categories.Select(Catalog.CatName)).ToArray();
    }

    public string[] TypeOptions { get; } = { "INVENTORY SUMMARY", "MAINTENANCE SUMMARY" };
    public string[] FacilityOptions { get; }
    public string[] CategoryOptions { get; }

    [ObservableProperty] private int _typeIx, _facilityIx, _categoryIx;
    [ObservableProperty] private bool _incSummary = true, _incIllustrations = true, _incTables = true, _incSchedule = true, _incSignature = true;
    [ObservableProperty] private IReadOnlyList<RItem> _items = Array.Empty<RItem>();
    [ObservableProperty] private string _docNo = "", _scopeText = "";

    partial void OnTypeIxChanged(int value) => Refresh();
    partial void OnFacilityIxChanged(int value) => Refresh();
    partial void OnCategoryIxChanged(int value) => Refresh();
    partial void OnIncSummaryChanged(bool value) => Refresh();
    partial void OnIncIllustrationsChanged(bool value) => Refresh();
    partial void OnIncTablesChanged(bool value) => Refresh();
    partial void OnIncScheduleChanged(bool value) => Refresh();
    partial void OnIncSignatureChanged(bool value) => Refresh();

    static RItem H(string t) => new() { Kind = RKind.Heading, T = new[] { t } };
    static RItem P(string t) => new() { Kind = RKind.Para, T = new[] { t } };
    static RItem Gap() => new() { Kind = RKind.Gap };
    static RItem Head(double[] w, int[] al, params string[] t) => new() { Kind = RKind.TableHead, T = t, Wt = w, Align = al };
    static RItem Row(double[] w, int[] al, bool alt, params string[] t) => new() { Kind = RKind.TableRow, T = t, Wt = w, Align = al, Alt = alt };

    public override void Refresh()
    {
        var fac = FacilityIx > 0 ? Store.Facilities[FacilityIx - 1] : null;
        EquipCategory? cat = CategoryIx > 0 ? Catalog.Categories[CategoryIx - 1] : null;
        var assets = Store.Assets.Where(a => (fac == null || a.Facility == fac) && (cat == null || a.Category == cat)).OrderBy(a => a.Id).ToList();
        string scope = $"{(fac == null ? "ALL FACILITIES" : fac.Code + " " + fac.Name.ToUpperInvariant())} · {(cat == null ? "ALL CATEGORIES" : Catalog.CatName(cat.Value))}";
        ScopeText = $"{assets.Count} ASSETS IN SCOPE";
        int seq = 31 + TypeIx * 7 + FacilityIx * 3 + CategoryIx;
        DocNo = $"AJMA/{(fac?.Code ?? "ALL").Replace("-", "")}/{(TypeIx == 0 ? "INV" : "MNT")}/2026-12/{seq:D4}";
        var items = new List<RItem>();
        int no = 1;
        var models = assets.GroupBy(a => a.Model).OrderBy(g => g.Key.Category).ThenBy(g => g.Key.Code).ToList();

        if (TypeIx == 0)
        {
            items.Add(new RItem { Kind = RKind.Title, T = new[] { "INVENTORY SUMMARY", $"EQUIPMENT HOLDINGS BY CATEGORY AND CONDITION · {scope}", "REPORTING PERIOD DEC 2026 · PREPARED 07 DEC 26 · ORIGINATOR: MATERIEL ACCOUNTING CELL" } });
            if (IncSummary)
            {
                items.Add(H($"{no++}. SUMMARY OF HOLDINGS"));
                items.Add(new RItem
                {
                    Kind = RKind.KeyVals, T = new[]
                    {
                        "TOTAL ASSETS HELD", assets.Count.ToString(), "AVAILABLE FOR ISSUE", assets.Count(a => a.Status == AdminStatus.Available).ToString(),
                        "UNDERGOING INSPECTION", assets.Count(a => a.Status == AdminStatus.Inspection).ToString(), "SCHEDULED FOR MAINTENANCE", assets.Count(a => a.Status == AdminStatus.Maintenance).ToString(),
                        "AWAITING REPLACEMENT PARTS", assets.Count(a => a.Status == AdminStatus.AwaitingParts).ToString(), "MEAN CONDITION INDEX", assets.Count == 0 ? "--" : $"{assets.Average(a => a.Score):0.0}",
                        "EQUIPMENT TYPES HELD", models.Count.ToString(), "GRADE D (UNSERVICEABLE)", assets.Count(a => a.Grade == "D").ToString(),
                    }
                });
                items.Add(P("Holdings are stated as recorded in the equipment register at close of business on the preparation date. Administrative status is derived from open work orders: an asset with a repair held for parts is shown as awaiting replacement parts, an asset inside an inspection appointment as undergoing inspection, and an asset with maintenance opening within fourteen days as scheduled for maintenance."));
                items.Add(Gap());
            }
            if (IncTables)
            {
                items.Add(H($"{no++}. HOLDINGS BY CATEGORY"));
                double[] w = { 3.4, 1, 1, 1, 1, 1, 1.2 }; int[] al = { -1, 1, 1, 1, 1, 1, 1 };
                items.Add(Head(w, al, "CATEGORY", "HELD", "AVAIL", "INSP", "MAINT", "PARTS", "COND IDX"));
                int r = 0;
                foreach (var g in assets.GroupBy(a => a.Category).OrderBy(g => g.Key))
                    items.Add(Row(w, al, r++ % 2 == 1, Catalog.CatName(g.Key), g.Count().ToString(), g.Count(a => a.Status == AdminStatus.Available).ToString(),
                        g.Count(a => a.Status == AdminStatus.Inspection).ToString(), g.Count(a => a.Status == AdminStatus.Maintenance).ToString(),
                        g.Count(a => a.Status == AdminStatus.AwaitingParts).ToString(), $"{g.Average(a => a.Score):0.0}"));
                items.Add(Gap());
            }
            if (IncIllustrations)
            {
                items.Add(H($"{no++}. EQUIPMENT TYPES HELD"));
                foreach (var chunk in models.Chunk(4))
                    items.Add(new RItem { Kind = RKind.Illus, Models = chunk.Select(g => g.Key).ToArray(), T = chunk.Select(g => $"HELD {g.Count()}").ToArray() });
                items.Add(Gap());
            }
            if (IncSchedule)
            {
                items.Add(H($"{no++}. ASSET SCHEDULE"));
                double[] w = { 1.2, 3, .9, .7, .7, 1.6, 1.2 }; int[] al = { -1, -1, -1, 1, 0, -1, 1 };
                items.Add(Head(w, al, "ASSET", "MODEL", "FACILITY", "YEAR", "GRADE", "ADMIN STATUS", "NEXT DUE"));
                int r = 0;
                foreach (var a in assets)
                    items.Add(Row(w, al, r++ % 2 == 1, a.Id, a.Model.Name.ToUpperInvariant(), a.Facility.Code, a.Year.ToString(), a.Grade, Catalog.StatusShort(a.Status), a.NextOpen == null ? "--" : Fmt.D(a.NextOpen.Start)));
                items.Add(Gap());
            }
        }
        else
        {
            var tasks = assets.SelectMany(a => a.Tasks).ToList();
            var done = tasks.Where(t => t.State == TaskState.Completed && t.End.Year == 2026).ToList();
            var open = tasks.Where(t => t.State != TaskState.Completed).OrderBy(t => t.Start).ToList();
            items.Add(new RItem { Kind = RKind.Title, T = new[] { "MAINTENANCE SUMMARY", $"WORK COMPLETED, WORK OUTSTANDING AND PARTS POSITION · {scope}", "REPORTING PERIOD JAN TO DEC 2026 · PREPARED 07 DEC 26 · ORIGINATOR: FLEET MAINTENANCE CONTROL" } });
            if (IncSummary)
            {
                items.Add(H($"{no++}. SUMMARY OF ACTIVITY"));
                items.Add(new RItem
                {
                    Kind = RKind.KeyVals, T = new[]
                    {
                        "WORK ORDERS COMPLETED", done.Count.ToString(), "WORK ORDERS OPEN", open.Count.ToString(),
                        "HELD FOR PARTS", open.Count(t => t.State == TaskState.AwaitingParts).ToString(), "IN PROGRESS", open.Count(t => t.State == TaskState.InProgress).ToString(),
                        "LABOUR HOURS BOOKED", $"{done.Sum(t => t.LabourHours):N0}", "EXPENDITURE TO DATE", Fmt.M(done.Sum(t => t.Cost)),
                        "COMPLETED ON TIME", done.Count == 0 ? "--" : $"{100.0 * done.Count(t => t.DelayDays == 0) / done.Count:0.0}%", "MEAN COST PER ORDER", done.Count == 0 ? "--" : Fmt.M(done.Average(t => t.Cost)),
                    }
                });
                items.Add(P("Expenditure comprises labour at the standard workshop rate and parts at unit cost on the day of issue. A work order is counted as completed on time when it closed within its planned work period."));
                items.Add(Gap());
            }
            if (IncTables)
            {
                items.Add(H($"{no++}. MONTHLY ACTIVITY"));
                double[] w = { 2, 1.4, 1.4, 1.4, 1.8 }; int[] al = { -1, 1, 1, 1, 1 };
                items.Add(Head(w, al, "MONTH", "COMPLETED", "ON TIME", "LABOUR H", "EXPENDITURE"));
                for (int m = 0; m < 12; m++)
                {
                    var set = done.Where(t => t.End.Month == m + 1).ToList();
                    items.Add(Row(w, al, m % 2 == 1, $"{DataStore.MonthLabels[m]} 2026", set.Count.ToString(), set.Count == 0 ? "--" : $"{100.0 * set.Count(t => t.DelayDays == 0) / set.Count:0}%",
                        $"{set.Sum(t => t.LabourHours):N0}", Fmt.M(set.Sum(t => t.Cost))));
                }
                items.Add(Gap());
            }
            if (IncIllustrations)
            {
                items.Add(H($"{no++}. WORK ORDERS BY EQUIPMENT TYPE"));
                foreach (var chunk in models.Chunk(4))
                    items.Add(new RItem { Kind = RKind.Illus, Models = chunk.Select(g => g.Key).ToArray(), T = chunk.Select(g => $"{g.Sum(a => a.Tasks.Count)} ORDERS").ToArray() });
                items.Add(Gap());
            }
            if (IncSchedule)
            {
                items.Add(H($"{no++}. OPEN WORK ORDERS"));
                double[] w = { 1.3, 1.1, 3, 1.1, .6, 1.4, 1.7 }; int[] al = { -1, -1, -1, -1, 1, -1, -1 };
                items.Add(Head(w, al, "ORDER", "ASSET", "TASK", "START", "DAYS", "STATE", "TECHNICIAN"));
                int r = 0;
                foreach (var t in open)
                    items.Add(Row(w, al, r++ % 2 == 1, t.Id, t.Asset.Id, t.Title.ToUpperInvariant(), Fmt.D(t.Start), t.Days.ToString(), Catalog.TaskStateName(t.State), t.Tech.Name.ToUpperInvariant()));
                items.Add(Gap());
                var shorts = open.Where(t => t.State == TaskState.AwaitingParts).SelectMany(t => t.Parts.Where(p => p.Part.Stock < p.Qty).Select(p => (t, p))).ToList();
                if (shorts.Count > 0)
                {
                    items.Add(H($"{no++}. PARTS SHORTAGES HOLDING WORK"));
                    double[] w2 = { 1.4, 3, 1.3, .8, .8, 1.5 }; int[] al2 = { -1, -1, -1, 1, 1, -1 };
                    items.Add(Head(w2, al2, "PART NO", "DESCRIPTION", "ORDER", "NEED", "STOCK", "SUPPLIER"));
                    r = 0;
                    foreach (var (t, p) in shorts)
                        items.Add(Row(w2, al2, r++ % 2 == 1, p.Part.PartNo, p.Part.Name.ToUpperInvariant(), t.Id, p.Qty.ToString(), p.Part.Stock.ToString(), p.Part.Supplier.Name.ToUpperInvariant()));
                    items.Add(Gap());
                }
            }
        }
        if (IncSignature)
            items.Add(new RItem { Kind = RKind.Sign, T = new[] { "PREPARED BY · MATERIEL ACCOUNTING", "CHECKED BY · DEPOT QUALITY", "RELEASED BY · DEPOT COMMANDANT" } });
        Items = items;
        Revision++;
    }

    string AsText()
    {
        var sb = new StringBuilder();
        sb.AppendLine("ALDERMARK JOINT MATERIEL AGENCY").AppendLine("CENTRAL DEPOT 04 · HOLLOWAY RIDGE").AppendLine(DocNo).AppendLine();
        foreach (var it in Items)
            switch (it.Kind)
            {
                case RKind.Title:
                    sb.AppendLine(it.T[0]).AppendLine(new string('=', it.T[0].Length)).AppendLine(it.T[1]).AppendLine(it.T[2]).AppendLine();
                    break;
                case RKind.Heading:
                    sb.AppendLine().AppendLine(it.T[0]).AppendLine(new string('-', it.T[0].Length));
                    break;
                case RKind.Para:
                    sb.AppendLine(it.T[0]);
                    break;
                case RKind.KeyVals:
                    for (int i = 0; i + 1 < it.T.Length; i += 2) sb.AppendLine($"  {it.T[i],-30} {it.T[i + 1]}");
                    break;
                case RKind.TableHead:
                case RKind.TableRow:
                    for (int i = 0; i < it.T.Length; i++)
                    {
                        int width = (int)Math.Round(it.Wt[i] * 11);
                        string cell = it.T[i].Length > width - 1 ? it.T[i][..Math.Max(1, width - 1)] : it.T[i];
                        sb.Append(i < it.Align.Length && it.Align[i] > 0 ? cell.PadLeft(width - 1) + " " : cell.PadRight(width));
                    }
                    sb.AppendLine();
                    break;
                case RKind.Illus:
                    sb.AppendLine("  " + string.Join("   ", it.Models.Select((m, i) => $"{m.Code} ({it.T[i]})")));
                    break;
                case RKind.Sign:
                    sb.AppendLine();
                    foreach (var s in it.T) sb.AppendLine($"  ______________________  {s}");
                    break;
            }
        sb.AppendLine().AppendLine("FICTIONAL DEMONSTRATION RECORD · NOT AN OPERATIONAL DOCUMENT");
        return sb.ToString();
    }

    string AsCsv()
    {
        var sb = new StringBuilder();
        string section = "";
        foreach (var it in Items)
        {
            if (it.Kind == RKind.Heading) section = it.T[0];
            else if (it.Kind == RKind.TableHead) sb.AppendLine().AppendLine($"\"{section}\"").AppendLine(string.Join(",", it.T.Select(t => $"\"{t}\"")));
            else if (it.Kind == RKind.TableRow) sb.AppendLine(string.Join(",", it.T.Select(t => $"\"{t}\"")));
        }
        return sb.ToString();
    }

    string FileStem => (TypeIx == 0 ? "inventory-summary" : "maintenance-summary") + "-2026-12";

    [RelayCommand] Task ExportText() => Main.ExportAsync(FileStem + ".txt", AsText());
    [RelayCommand] Task ExportCsv() => Main.ExportAsync(FileStem + ".csv", AsCsv());
    [RelayCommand] void Type(string ix) => TypeIx = int.Parse(ix);
}
