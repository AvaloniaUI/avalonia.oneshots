using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FauveBank.Controls;
using FauveBank.Models;
using FauveBank.Services;

namespace FauveBank.ViewModels;

public partial class CategoryStatVm : ObservableObject
{
    public CategoryStatVm(Category category, decimal amount, decimal previous, double share, int index)
    {
        Category = category;
        Name = category.Name;
        Amount = amount;
        Share = Money.Percent(share);
        Tint = Ink.B(category.Color);
        Index = index;
        var delta = amount - previous;
        Delta = previous == 0 ? "NEW" : Money.Percent((double)(delta / previous), true);
        IsUp = delta > 0;
    }

    public Category Category { get; }
    public string Name { get; }
    public decimal Amount { get; }
    public string Share { get; }
    public string Delta { get; }
    public bool IsUp { get; }
    public IBrush Tint { get; }
    public int Index { get; }

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public sealed class MerchantStatVm
{
    public MerchantStatVm(string key, string name, decimal amount, int count, double share)
    {
        LogoKey = key;
        Name = name;
        Amount = amount;
        Count = count == 1 ? "1 PURCHASE" : count + " PURCHASES";
        Bar = Math.Max(0.02, share);
    }

    public string LogoKey { get; }
    public string Name { get; }
    public decimal Amount { get; }
    public string Count { get; }
    public double Bar { get; }
}

public sealed class RecurringFindVm
{
    public RecurringFindVm(string key, string name, decimal typical, string cadence, DateTime next, int seen, string categoryId)
    {
        LogoKey = key;
        Name = name;
        Typical = typical;
        Cadence = cadence;
        Next = "NEXT " + Money.Upper(Money.DayShort(next));
        Yearly = typical * 12;
        Seen = seen + " CHARGES FOUND";
        CategoryId = categoryId;
    }

    public string LogoKey { get; }
    public string Name { get; }
    public decimal Typical { get; }
    public decimal Yearly { get; }
    public string Cadence { get; }
    public string Next { get; }
    public string Seen { get; }
    public string CategoryId { get; }
}

public partial class SpendingViewModel : ViewModelBase
{
    private readonly Ledger _ledger;
    private DateTime _month;

    public SpendingViewModel(Ledger ledger)
    {
        _ledger = ledger;
        _month = new DateTime(ledger.Today.Year, ledger.Today.Month, 1);
        ledger.Changed += Refresh;
        Privacy.Changed += Refresh;
        Refresh();
    }

    [ObservableProperty] public partial string MonthLabel { get; set; } = "";
    [ObservableProperty] public partial bool CanGoNext { get; set; }
    [ObservableProperty] public partial bool CanGoPrev { get; set; } = true;
    [ObservableProperty] public partial decimal Total { get; set; }
    [ObservableProperty] public partial string TotalNote { get; set; } = "";
    [ObservableProperty] public partial List<SliceDatum> Slices { get; set; } = new();
    [ObservableProperty] public partial List<SliceDatum> Lifted { get; set; } = new();
    [ObservableProperty] public partial List<CategoryStatVm> Legend { get; set; } = new();
    [ObservableProperty] public partial CategoryStatVm? Selected { get; set; }
    [ObservableProperty] public partial bool HasSelection { get; set; }
    [ObservableProperty] public partial string CentreLabel { get; set; } = "";
    [ObservableProperty] public partial decimal CentreAmount { get; set; }
    [ObservableProperty] public partial string CentreNote { get; set; } = "";
    [ObservableProperty] public partial string BreakdownTitle { get; set; } = "";
    [ObservableProperty] public partial List<MerchantStatVm> TopMerchants { get; set; } = new();
    [ObservableProperty] public partial List<TxnRowVm> Purchases { get; set; } = new();
    [ObservableProperty] public partial List<ChartPoint> History { get; set; } = new();
    [ObservableProperty] public partial IBrush HistoryBrush { get; set; } = Ink.B(Ink.Violet);
    [ObservableProperty] public partial string HistoryTitle { get; set; } = "";
    [ObservableProperty] public partial string HistoryNote { get; set; } = "";
    [ObservableProperty] public partial List<ChartPoint> CompareThis { get; set; } = new();
    [ObservableProperty] public partial List<ChartPoint> ComparePrev { get; set; } = new();
    [ObservableProperty] public partial string CompareThisLabel { get; set; } = "";
    [ObservableProperty] public partial string ComparePrevLabel { get; set; } = "";
    [ObservableProperty] public partial string CompareNote { get; set; } = "";
    [ObservableProperty] public partial List<RecurringFindVm> Recurring { get; set; } = new();
    [ObservableProperty] public partial decimal RecurringMonthly { get; set; }
    [ObservableProperty] public partial List<DayDatum> Heat { get; set; } = new();
    [ObservableProperty] public partial DateTime HeatEnd { get; set; }
    [ObservableProperty] public partial string HeatDayLabel { get; set; } = "";
    [ObservableProperty] public partial decimal HeatDayTotal { get; set; }
    [ObservableProperty] public partial string HeatDayNote { get; set; } = "";
    [ObservableProperty] public partial List<TxnRowVm> HeatDayRows { get; set; } = new();

    [RelayCommand]
    private void Prev()
    {
        _month = _month.AddMonths(-1);
        Selected = null;
        Refresh();
    }

    [RelayCommand]
    private void Next()
    {
        _month = _month.AddMonths(1);
        Selected = null;
        Refresh();
    }

    [RelayCommand]
    private void Pick(CategoryStatVm stat) => Selected = Selected == stat ? null : stat;

    [RelayCommand]
    private void ClearPick() => Selected = null;

    /// <summary>Called by the donut when a slice is clicked.</summary>
    public void PickIndex(int index)
    {
        if (index < 0 || index >= Legend.Count) return;
        Pick(Legend[index]);
    }

    public void PickDay(DateTime date)
    {
        date = date.Date;
        var rows = _ledger.Spending(date, date.AddDays(1)).Where(t => t.CategoryId != "home").ToList();
        HeatDayLabel = Money.Upper(date.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture));
        HeatDayTotal = -rows.Sum(t => t.Amount);
        HeatDayNote = rows.Count == 0 ? "A NO-SPEND DAY" : rows.Count == 1 ? "1 PURCHASE" : rows.Count + " PURCHASES";
        HeatDayRows = Lists.Rows(rows, _ledger, 6);
    }

    partial void OnSelectedChanged(CategoryStatVm? value)
    {
        foreach (var l in Legend) l.IsSelected = l == value;
        HasSelection = value is not null;
        BuildSelection();
    }

    private void Refresh()
    {
        var keep = Selected?.Category.Id;
        var first = new DateTime(Ledger.Anchor.Year, Ledger.Anchor.Month, 1);
        var current = new DateTime(_ledger.Today.Year, _ledger.Today.Month, 1);
        if (_month > current) _month = current;
        if (_month < first) _month = first;
        CanGoNext = _month < current;
        CanGoPrev = _month > first;
        MonthLabel = Money.Upper(Money.Month(_month));

        var end = _month.AddMonths(1);
        var prevStart = _month.AddMonths(-1);
        var spend = _ledger.Spending(_month, end).ToList();
        var prev = _ledger.Spending(prevStart, _month).ToList();
        Total = -spend.Sum(t => t.Amount);
        var prevTotal = -prev.Sum(t => t.Amount);
        var partial = _month == current;
        TotalNote = prevTotal == 0 ? "" : partial
            ? $"{Money.Format(prevTotal, cents: false)} in all of {prevStart.ToString("MMMM", CultureInfo.InvariantCulture)}"
            : $"{Money.Percent((double)((Total - prevTotal) / prevTotal), true)} against {prevStart.ToString("MMMM", CultureInfo.InvariantCulture)}";

        var legend = new List<CategoryStatVm>();
        foreach (var c in Categories.Spending())
        {
            var amount = -spend.Where(t => t.CategoryId == c.Id).Sum(t => t.Amount);
            if (amount <= 0) continue;
            var before = -prev.Where(t => t.CategoryId == c.Id).Sum(t => t.Amount);
            legend.Add(new CategoryStatVm(c, amount, before, Total == 0 ? 0 : (double)(amount / Total), 0));
        }
        legend = legend.OrderByDescending(l => l.Amount)
            .Select((l, i) => new CategoryStatVm(l.Category, l.Amount, -prev.Where(t => t.CategoryId == l.Category.Id).Sum(t => t.Amount), Total == 0 ? 0 : (double)(l.Amount / Total), i))
            .ToList();
        Legend = legend;
        Slices = legend.Select(l => new SliceDatum(l.Name, (double)l.Amount, l.Tint)).ToList();

        // month against month, by category
        var cats = legend.Take(6).Select(l => l.Category).ToList();
        CompareThis = cats.Select(c => new ChartPoint(Short(c.Name), (double)-spend.Where(t => t.CategoryId == c.Id).Sum(t => t.Amount))).ToList();
        ComparePrev = cats.Select(c => new ChartPoint(Short(c.Name), (double)-prev.Where(t => t.CategoryId == c.Id).Sum(t => t.Amount))).ToList();
        CompareThisLabel = Money.Upper(_month.ToString("MMMM", CultureInfo.InvariantCulture));
        ComparePrevLabel = Money.Upper(prevStart.ToString("MMMM", CultureInfo.InvariantCulture));
        var mover = legend.Select(l => (l, d: l.Amount + prev.Where(t => t.CategoryId == l.Category.Id).Sum(t => t.Amount)))
            .OrderByDescending(x => Math.Abs(x.d)).FirstOrDefault();
        CompareNote = mover.l is null ? "" : $"{mover.l.Name} moved the most: {M(mover.d, true, true)} against {prevStart.ToString("MMMM", CultureInfo.InvariantCulture)}.";

        BuildRecurring();
        BuildHeat();

        var again = keep is null ? null : legend.FirstOrDefault(l => l.Category.Id == keep);
        if (again != Selected) Selected = again;
        else
        {
            foreach (var l in Legend) l.IsSelected = l == Selected;
            BuildSelection();
        }
    }

    private static string Short(string name) => name switch
    {
        "Home & bills" => "Home",
        "Culture & nights" => "Culture",
        "Subscriptions" => "Subs",
        "Eating out" => "Eating",
        _ => name
    };

    private void BuildSelection()
    {
        var end = _month.AddMonths(1);
        var sel = Selected;
        var spend = _ledger.Spending(_month, end).Where(t => sel is null || t.CategoryId == sel.Category.Id).ToList();
        var total = -spend.Sum(t => t.Amount);

        var transparent = Brushes.Transparent;
        Lifted = Legend.Select(l => new SliceDatum(l.Name, (double)l.Amount, l == sel ? l.Tint : transparent)).ToList();

        CentreLabel = sel is null ? "SPENT" : Money.Upper(sel.Name);
        CentreAmount = total;
        CentreNote = sel is null ? $"{spend.Count} PAYMENTS" : $"{sel.Share} OF THE MONTH · {spend.Count} PAYMENTS";
        BreakdownTitle = sel is null ? "WHERE IT WENT" : Money.Upper(sel.Name) + ", UP CLOSE";

        var groups = spend.GroupBy(t => t.MerchantId)
            .Select(g => (Key: g.Key, Name: g.First().Title, Amount: -g.Sum(t => t.Amount), Count: g.Count()))
            .OrderByDescending(g => g.Amount).Take(5).ToList();
        var top = groups.Count > 0 ? groups[0].Amount : 1;
        TopMerchants = groups.Select(g => new MerchantStatVm(g.Key, g.Name, g.Amount, g.Count, (double)(g.Amount / top))).ToList();
        Purchases = Lists.Rows(spend.OrderBy(t => t.Amount), _ledger, 5);

        // the same slice of spending over the last twelve months
        var history = new List<ChartPoint>();
        var values = new List<decimal>();
        for (var k = 11; k >= 0; k--)
        {
            var m = new DateTime(_ledger.Today.Year, _ledger.Today.Month, 1).AddMonths(-k);
            var v = -_ledger.Spending(m, m.AddMonths(1)).Where(t => sel is null || t.CategoryId == sel.Category.Id).Sum(t => t.Amount);
            values.Add(v);
            history.Add(new ChartPoint(m.ToString("MMM", CultureInfo.InvariantCulture), (double)v));
        }
        History = history;
        HistoryBrush = sel?.Tint ?? Ink.B(Ink.Violet);
        HistoryTitle = sel is null ? "TWELVE MONTHS OF SPENDING" : "TWELVE MONTHS OF " + Money.Upper(sel.Name);
        var avg = values.Take(11).DefaultIfEmpty(0).Average();
        HistoryNote = $"Typical month {M(Math.Round(avg, 0))} · highest {M(values.Max())}";
    }

    private void BuildRecurring()
    {
        // Detection, not configuration: look for merchants charged about once a month for a steady amount.
        var found = new List<RecurringFindVm>();
        decimal monthly = 0;
        foreach (var g in _ledger.Txns.Where(t => t.Amount < 0 && Categories.Get(t.CategoryId).IsSpend).GroupBy(t => t.MerchantId))
        {
            var list = g.OrderBy(t => t.When).ToList();
            if (list.Count < 3) continue;
            var gaps = new List<double>();
            for (var i = 1; i < list.Count; i++) gaps.Add((list[i].When.Date - list[i - 1].When.Date).TotalDays);
            gaps.Sort();
            var median = gaps[gaps.Count / 2];
            if (median < 26 || median > 35) continue;
            var steady = gaps.Count(x => x >= 24 && x <= 37) >= gaps.Count * 0.8;
            var amounts = list.Select(t => -t.Amount).OrderBy(a => a).ToList();
            if (!steady || amounts[^1] > amounts[0] * 1.7m) continue;
            var last = list[^1];
            if ((_ledger.Today - last.When.Date).TotalDays > 45) continue;
            var typical = amounts[amounts.Count / 2];
            var next = last.When.Date.AddMonths(1);
            var varies = amounts[^1] - amounts[0] > 0.01m;
            found.Add(new RecurringFindVm(g.Key, last.Title, typical,
                (varies ? "MONTHLY · VARIES" : "MONTHLY · FIXED") + " · AROUND THE " + Ordinal(last.When.Day), next, list.Count, last.CategoryId));
            monthly += typical;
        }
        Recurring = found.OrderByDescending(f => f.Typical).ToList();
        RecurringMonthly = monthly;
    }

    private static string Ordinal(int day)
    {
        var suffix = day % 100 is 11 or 12 or 13 ? "TH" : (day % 10) switch { 1 => "ST", 2 => "ND", 3 => "RD", _ => "TH" };
        return day + suffix;
    }

    private void BuildHeat()
    {
        var end = _month.AddMonths(1).AddDays(-1);
        if (end > _ledger.Today) end = _ledger.Today;
        var start = end.AddDays(-7 * 26);
        var totals = new Dictionary<DateTime, decimal>();
        foreach (var t in _ledger.Spending(start, end.AddDays(1)))
        {
            // rent would drown everything else, so the heatmap follows discretionary spending
            if (t.CategoryId == "home") continue;
            totals[t.When.Date] = totals.GetValueOrDefault(t.When.Date) - t.Amount;
        }
        var data = new List<DayDatum>();
        for (var d = start; d <= end; d = d.AddDays(1))
            data.Add(new DayDatum(d, (double)Math.Min(totals.GetValueOrDefault(d), 260m)));
        Heat = data;
        HeatEnd = end;
        PickDay(end);
    }
}
