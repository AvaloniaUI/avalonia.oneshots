using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Quartermaster.Controls;
using Quartermaster.Drawing;
using Quartermaster.Models;

namespace Quartermaster.ViewModels;

public partial class AssetCard : ObservableObject
{
    readonly InventoryVm _owner;
    public AssetCard(InventoryVm owner, Asset a)
    {
        _owner = owner; Asset = a;
        _isPicked = owner.Picked.Contains(a);
        var last = a.LastCompleted; var next = a.NextOpen;
        LastService = last == null ? "NO RECORD" : Fmt.D(last.End);
        NextDue = next == null ? "NONE SCHEDULED" : $"{Fmt.D(next.Start)} · {Catalog.TaskTypeName(next.Type)}";
    }
    public Asset Asset { get; }
    public string Id => Asset.Id;
    public string Serial => Asset.Serial;
    public EquipModel Model => Asset.Model;
    public string ModelName => Asset.Model.Name.ToUpperInvariant();
    public string Facility => Asset.Facility.Code;
    public string Grade => Asset.Grade;
    public IBrush GradeBrush => Ink.Grade(Asset.Grade);
    public string GradeText => $"{Asset.GradeText} · {Asset.Score:0}";
    public IBrush StatusBrush => Ink.Status(Asset.Status);
    public string StatusText => Catalog.StatusName(Asset.Status);
    public string Usage => $"{Asset.Year} · {Asset.UsageText.ToUpperInvariant()}";
    public string LastService { get; }
    public string NextDue { get; }
    [ObservableProperty] private bool _isPicked;
    partial void OnIsPickedChanged(bool value) => _owner.SetPicked(Asset, value);
    [RelayCommand] void Open() => _owner.Main.OpenDossierCommand.Execute(Asset);
}

public sealed record CardGroup(string Title, bool HasTitle, IReadOnlyList<AssetCard> Cards);

/// <summary>A row of the inventory table: either one asset or a group heading with its assets as children.</summary>
public partial class InvRow : ObservableObject
{
    readonly InventoryVm _owner;
    public InvRow(InventoryVm owner, Asset? a, string title = "")
    {
        _owner = owner; Asset = a; Id = a?.Id ?? title;
        if (a == null) return;
        _isPicked = owner.Picked.Contains(a);
        ModelName = a.Model.Name; Category = Catalog.CatShort(a.Category); Facility = a.Facility.Code; Grade = a.Grade;
        Score = $"{a.Score:0}"; Status = Catalog.StatusShort(a.Status); Year = a.Year.ToString(); Usage = a.UsageText;
        var last = a.LastCompleted; var next = a.NextOpen;
        LastService = last == null ? "--" : Fmt.D(last.End);
        NextDue = next == null ? "--" : Fmt.D(next.Start);
        Location = a.Location; Serial = a.Serial;
    }
    public Asset? Asset { get; }
    public bool IsGroup => Asset == null;
    public bool IsAsset => Asset != null;
    public string Id { get; }
    public string Serial { get; } = "";
    public string ModelName { get; init; } = "";
    public string Category { get; } = "";
    public string Facility { get; } = "";
    public string Grade { get; } = "";
    public string Score { get; init; } = "";
    public string Status { get; init; } = "";
    public string Year { get; } = "";
    public string Usage { get; } = "";
    public string LastService { get; } = "";
    public string NextDue { get; } = "";
    public string Location { get; } = "";
    public List<InvRow> Children { get; } = new();
    public bool HasChildren => Children.Count > 0;
    [ObservableProperty] private bool _isExpanded = true;
    [ObservableProperty] private bool _isPicked;

    bool _quiet;
    public void SetPickedQuietly(bool v) { _quiet = true; IsPicked = v; _quiet = false; }

    partial void OnIsPickedChanged(bool value)
    {
        if (_quiet) return;
        if (Asset != null) _owner.SetPicked(Asset, value);
        else
        {
            foreach (var c in Children) { c.SetPickedQuietly(value); if (c.Asset != null) _owner.SetPicked(c.Asset, value, false); }
            _owner.PickedChanged();
        }
    }

    [RelayCommand]
    void Open()
    {
        if (Asset != null) _owner.Main.OpenDossierCommand.Execute(Asset);
    }
}

public partial class SortKey : ObservableObject
{
    public required string Name { get; init; }
    public required int No { get; init; }
    [ObservableProperty] private bool _desc;
    public string Label => $"{No}  {Name}  {(Desc ? "DESC" : "ASC")}";
    partial void OnDescChanged(bool value) => OnPropertyChanged(nameof(Label));
}

public partial class InventoryVm : WorkspaceVm
{
    public InventoryVm(MainViewModel main) : base(main)
    {
        CategoryOptions = new[] { "ALL CATEGORIES" }.Concat(Catalog.Categories.Select(Catalog.CatName)).ToArray();
        FacilityOptions = new[] { "ALL FACILITIES" }.Concat(Store.Facilities.Select(f => $"{f.Code} · {f.Name.ToUpperInvariant()}")).ToArray();
        StatusOptions = new[] { "ANY STATUS" }.Concat(Catalog.Statuses.Select(Catalog.StatusName)).ToArray();
        ModelOptions = new[] { "ANY MODEL" }.Concat(Store.Models.Select(m => $"{m.Code} · {m.Name.ToUpperInvariant()}")).ToArray();
        Sorts.Add(NewKey("ASSET ID", 1, false));
    }

    public string[] CategoryOptions { get; }
    public string[] FacilityOptions { get; }
    public string[] StatusOptions { get; }
    public string[] ModelOptions { get; }
    public string[] GradeOptions { get; } = { "ANY GRADE", "A · SERVICEABLE", "B · LIMITATIONS", "C · DEGRADED", "D · UNSERVICEABLE" };
    public string[] GroupOptions { get; } = { "NO GROUPING", "BY CATEGORY", "BY FACILITY", "BY ADMIN STATUS", "BY CONDITION GRADE", "BY MODEL" };
    public string[] SortOptions { get; } = { "ASSET ID", "CATEGORY", "MODEL", "FACILITY", "CONDITION", "STATUS", "YEAR", "USAGE", "NEXT DUE" };
    public ObservableCollection<SortKey> Sorts { get; } = new();
    public HashSet<Asset> Picked { get; } = new();
    public List<Asset> Filtered { get; private set; } = new();

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private int _categoryIx, _facilityIx, _statusIx, _gradeIx, _modelIx, _groupIx;
    [ObservableProperty] private double _maxScore = 100;
    [ObservableProperty] private bool _defectsOnly, _dueSoonOnly, _showAdvanced;
    [ObservableProperty] private int _viewIx;
    [ObservableProperty] private int _addSortIx = -1;
    [ObservableProperty] private int _page;
    [ObservableProperty] private string _pageText = "", _summary = "", _pickedText = "", _maxScoreText = "ANY";
    [ObservableProperty] private bool _hasPicked, _canAddSort = true;
    [ObservableProperty] private IReadOnlyList<CardGroup> _pageGroups = Array.Empty<CardGroup>();
    [ObservableProperty] private IReadOnlyList<InvRow> _tableRows = Array.Empty<InvRow>();
    [ObservableProperty] private IReadOnlyList<object> _matrixRows = Array.Empty<object>();
    [ObservableProperty] private int _pickRevision;

    public bool IsCatalogue => ViewIx == 0;
    public bool IsTable => ViewIx == 1;
    public bool IsMatrix => ViewIx == 2;
    const int PageSize = 24;
    bool _loading;

    partial void OnSearchChanged(string value) => Rebuild(true);
    partial void OnCategoryIxChanged(int value) => Rebuild(true);
    partial void OnFacilityIxChanged(int value) => Rebuild(true);
    partial void OnStatusIxChanged(int value) => Rebuild(true);
    partial void OnGradeIxChanged(int value) => Rebuild(true);
    partial void OnModelIxChanged(int value) => Rebuild(true);
    partial void OnGroupIxChanged(int value) => Rebuild(true);
    partial void OnDefectsOnlyChanged(bool value) => Rebuild(true);
    partial void OnDueSoonOnlyChanged(bool value) => Rebuild(true);
    partial void OnMaxScoreChanged(double value)
    {
        MaxScoreText = value >= 100 ? "ANY" : $"<= {value:0}";
        Rebuild(true);
    }

    partial void OnViewIxChanged(int value)
    {
        OnPropertyChanged(nameof(IsCatalogue)); OnPropertyChanged(nameof(IsTable)); OnPropertyChanged(nameof(IsMatrix));
        Present();
    }

    partial void OnAddSortIxChanged(int value)
    {
        if (value < 0) return;
        string name = SortOptions[value];
        if (Sorts.Count < 3 && Sorts.All(s => s.Name != name))
        {
            Sorts.Add(NewKey(name, Sorts.Count + 1, false));
            Rebuild(false);
        }
        CanAddSort = Sorts.Count < 3;
        Avalonia.Threading.Dispatcher.UIThread.Post(() => AddSortIx = -1);
    }

    SortKey NewKey(string name, int no, bool desc)
    {
        var k = new SortKey { Name = name, No = no, Desc = desc };
        k.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SortKey.Desc)) Rebuild(false); };
        return k;
    }

    [RelayCommand]
    void FlipSort(SortKey k) => k.Desc = !k.Desc;

    [RelayCommand]
    void RemoveSort(SortKey k)
    {
        Sorts.Remove(k);
        var keep = Sorts.ToList();
        Sorts.Clear();
        for (int i = 0; i < keep.Count; i++) Sorts.Add(NewKey(keep[i].Name, i + 1, keep[i].Desc));
        CanAddSort = true;
        Rebuild(false);
    }

    [RelayCommand]
    void View(string ix) => ViewIx = int.Parse(ix);

    [RelayCommand]
    void ToggleAdvanced() => ShowAdvanced = !ShowAdvanced;

    [RelayCommand]
    void ClearFilters()
    {
        _loading = true;
        Search = ""; CategoryIx = FacilityIx = StatusIx = GradeIx = ModelIx = 0; MaxScore = 100; DefectsOnly = DueSoonOnly = false;
        _loading = false;
        Rebuild(true);
    }

    [RelayCommand]
    void PageStep(string dir)
    {
        int pages = Math.Max(1, (int)Math.Ceiling(Filtered.Count / (double)PageSize));
        Page = Math.Clamp(Page + (dir == "next" ? 1 : -1), 0, pages - 1);
        Present();
    }

    public override void Refresh() => Rebuild(false);

    static IComparable KeyOf(Asset a, string name) => name switch
    {
        "CATEGORY" => (int)a.Category,
        "MODEL" => a.Model.Name,
        "FACILITY" => a.Facility.Code,
        "CONDITION" => a.Score,
        "STATUS" => (int)a.Status,
        "YEAR" => a.Year,
        "USAGE" => a.Usage,
        "NEXT DUE" => a.NextOpen?.Start ?? DateTime.MaxValue,
        _ => a.Id,
    };

    string GroupOf(Asset a) => GroupIx switch
    {
        1 => Catalog.CatName(a.Category),
        2 => $"{a.Facility.Code} · {a.Facility.Name.ToUpperInvariant()}",
        3 => Catalog.StatusName(a.Status),
        4 => $"GRADE {a.Grade} · {a.GradeText}",
        5 => $"{a.Model.Code} · {a.Model.Name.ToUpperInvariant()}",
        _ => "",
    };

    IComparable GroupOrder(Asset a) => GroupIx switch
    {
        1 => (int)a.Category, 2 => a.Facility.Code, 3 => (int)a.Status, 4 => a.Grade, 5 => a.Model.Code, _ => 0,
    };

    void Rebuild(bool resetPage)
    {
        if (_loading) return;
        // drop references to assets that no longer exist (after a baseline restore)
        Picked.RemoveWhere(a => !ReferenceEquals(Store.AssetById(a.Id), a));
        string q = Search.Trim();
        IEnumerable<Asset> set = Store.Assets;
        if (q.Length > 0)
            set = set.Where(a => a.Id.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Serial.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Model.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Model.Code.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Pool.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Location.Contains(q, StringComparison.OrdinalIgnoreCase)
                || a.Facility.Code.Contains(q, StringComparison.OrdinalIgnoreCase));
        if (CategoryIx > 0) set = set.Where(a => (int)a.Category == CategoryIx - 1);
        if (FacilityIx > 0) set = set.Where(a => a.Facility == Store.Facilities[FacilityIx - 1]);
        if (StatusIx > 0) set = set.Where(a => (int)a.Status == StatusIx - 1);
        if (GradeIx > 0) set = set.Where(a => a.Grade == "ABCD"[GradeIx - 1].ToString());
        if (ModelIx > 0) set = set.Where(a => a.Model == Store.Models[ModelIx - 1]);
        if (MaxScore < 100) set = set.Where(a => a.Score <= MaxScore);
        if (DefectsOnly) set = set.Where(a => a.Findings.Count > 0);
        if (DueSoonOnly) set = set.Where(a => a.NextOpen is { } t && t.Start <= DataStore.Today.AddDays(30));

        IOrderedEnumerable<Asset> ordered = set.OrderBy(GroupOrder);
        foreach (var k in Sorts)
        {
            string name = k.Name;
            ordered = k.Desc ? ordered.ThenByDescending(a => KeyOf(a, name)) : ordered.ThenBy(a => KeyOf(a, name));
        }
        Filtered = ordered.ThenBy(a => a.Id).ToList();
        if (resetPage) Page = 0;
        Summary = $"{Filtered.Count} OF {Store.Assets.Count} ASSETS";
        Present();
        PickedChanged();
    }

    void Present()
    {
        int pages = Math.Max(1, (int)Math.Ceiling(Filtered.Count / (double)PageSize));
        if (Page >= pages) Page = pages - 1;
        PageText = $"SHEET {Page + 1} OF {pages}";
        if (IsCatalogue)
        {
            PageGroups = Filtered.Skip(Page * PageSize).Take(PageSize).GroupBy(GroupOf)
                .Select(g => new CardGroup(g.Key, g.Key.Length > 0, g.Select(a => new AssetCard(this, a)).ToList())).ToList();
        }
        else if (IsTable)
        {
            if (GroupIx == 0) TableRows = Filtered.Select(a => new InvRow(this, a)).ToList();
            else
                TableRows = Filtered.GroupBy(GroupOf).Select(g =>
                {
                    var list = g.ToList();
                    var row = new InvRow(this, null, g.Key)
                    {
                        ModelName = $"{list.Count} ASSETS", Score = $"{list.Average(a => a.Score):0}",
                        Status = $"{list.Count(a => a.Status == AdminStatus.Available)} AVAIL"
                    };
                    row.Children.AddRange(list.Select(a => new InvRow(this, a)));
                    row.SetPickedQuietly(list.All(Picked.Contains));
                    return row;
                }).ToList();
        }
        else
        {
            var rows = new List<object>();
            string? last = null;
            foreach (var a in Filtered)
            {
                string g = GroupOf(a);
                if (GroupIx > 0 && g != last)
                {
                    rows.Add(GroupIx == 1 ? g + "   ·   " + string.Join("  ", Catalog.SubsOf(a.Category).Select((s, i) => $"{i + 1:D2} {s.Name.ToUpperInvariant()}")) : g);
                    last = g;
                }
                rows.Add(a);
            }
            MatrixRows = rows;
        }
    }

    public void SetPicked(Asset a, bool on, bool notify = true)
    {
        if (on) Picked.Add(a); else Picked.Remove(a);
        if (notify) PickedChanged();
    }

    public void PickedChanged()
    {
        HasPicked = Picked.Count > 0;
        PickedText = $"{Picked.Count} SELECTED";
        PickRevision++;
    }

    [RelayCommand]
    void TogglePick(Asset a) => SetPicked(a, !Picked.Contains(a));

    [RelayCommand]
    void PickAll()
    {
        foreach (var a in Filtered) Picked.Add(a);
        Present();
        PickedChanged();
    }

    [RelayCommand]
    void ClearPicked()
    {
        Picked.Clear();
        Present();
        PickedChanged();
    }

    [RelayCommand]
    void ScheduleInspections()
    {
        var list = Picked.OrderBy(a => a.Id).ToList();
        if (list.Count == 0) return;
        Store.Batch(() =>
        {
            for (int i = 0; i < list.Count; i++) Store.AddTask(list[i], TaskType.Inspection, 2 + i % 5, 1);
        });
        Main.Notice = $"{list.Count} INSPECTION WORK ORDER{(list.Count == 1 ? "" : "S")} RAISED";
        Picked.Clear();
        Rebuild(false);
    }

    [RelayCommand]
    Task ExportCsv()
    {
        var list = Picked.Count > 0 ? Filtered.Where(Picked.Contains).ToList() : Filtered;
        var sb = new StringBuilder("asset_id,serial,category,model,facility,pool,year,usage,condition_index,grade,admin_status,location,last_service,next_due\n");
        foreach (var a in list)
            sb.Append(a.Id).Append(',').Append(a.Serial).Append(',').Append(Catalog.CatShort(a.Category)).Append(',').Append('"').Append(a.Model.Name).Append('"').Append(',')
                .Append(a.Facility.Code).Append(',').Append('"').Append(a.Pool).Append('"').Append(',').Append(a.Year).Append(',').Append($"{a.Usage:0}").Append(',')
                .Append($"{a.Score:0}").Append(',').Append(a.Grade).Append(',').Append(Catalog.StatusShort(a.Status)).Append(',').Append('"').Append(a.Location).Append('"').Append(',')
                .Append(a.LastCompleted == null ? "" : a.LastCompleted.End.ToString("yyyy-MM-dd")).Append(',')
                .Append(a.NextOpen == null ? "" : a.NextOpen.Start.ToString("yyyy-MM-dd")).Append('\n');
        return Main.ExportAsync("asset-register.csv", sb.ToString());
    }
}

public partial class Tally : ObservableObject
{
    public int Index { get; init; }
    public required string Name { get; init; }
    public required string Count { get; init; }
    public required string Pct { get; init; }
    public required IBrush Brush { get; init; }
    [ObservableProperty] private bool _isActive;
}

public partial class AvailabilityVm : WorkspaceVm
{
    public AvailabilityVm(MainViewModel main) : base(main) =>
        FacilityOptions = new[] { "ALL FACILITIES" }.Concat(Store.Facilities.Select(f => $"{f.Code} · {f.Name.ToUpperInvariant()}")).ToArray();

    public string[] FacilityOptions { get; }
    [ObservableProperty] private int _facilityIx;
    [ObservableProperty] private bool _byCondition, _silhouettes;
    [ObservableProperty] private int _highlight = -1;
    [ObservableProperty] private IReadOnlyList<UnitSection> _sections = Array.Empty<UnitSection>();
    [ObservableProperty] private IReadOnlyList<Tally> _tallies = Array.Empty<Tally>();
    [ObservableProperty] private double _available, _total = 1;
    [ObservableProperty] private string _fleetText = "", _fleetDetail = "";

    partial void OnFacilityIxChanged(int value) => Refresh();

    public override void Refresh()
    {
        var set = FacilityIx == 0 ? Store.Assets : Store.Assets.Where(a => a.Facility == Store.Facilities[FacilityIx - 1]).ToList();
        Sections = Catalog.Categories.Select(c => new UnitSection(c, set.Where(a => a.Category == c).OrderBy(a => (int)a.Status).ThenBy(a => a.Id).ToList()))
            .Where(s => s.Assets.Count > 0).ToList();
        Total = Math.Max(1, set.Count);
        Available = set.Count(a => a.Status == AdminStatus.Available);
        FleetText = $"{100 * Available / Total:0.0}% OF HOLDINGS AVAILABLE FOR ISSUE";
        FleetDetail = $"{Available:0} OF {set.Count} ASSETS AVAILABLE FOR ISSUE";
        Tallies = Catalog.Statuses.Select(s =>
        {
            int n = set.Count(a => a.Status == s);
            return new Tally { Index = (int)s, Name = Catalog.StatusName(s), Count = n.ToString(), Pct = $"{100.0 * n / Total:0.0}%", Brush = Ink.Status(s), IsActive = Highlight == (int)s };
        }).ToList();
        Revision++;
    }

    [RelayCommand]
    void ToggleHighlight(Tally t)
    {
        Highlight = Highlight == t.Index ? -1 : t.Index;
        foreach (var x in Tallies) x.IsActive = x.Index == Highlight;
    }

    [RelayCommand]
    void ColourBy(string mode) => ByCondition = mode == "condition";

    [RelayCommand]
    void UnitStyle(string mode) => Silhouettes = mode == "silhouette";
}
