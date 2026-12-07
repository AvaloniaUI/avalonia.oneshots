using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FauveBank.Models;
using FauveBank.Services;

namespace FauveBank.ViewModels;

public sealed class HighlightVm
{
    public HighlightVm(string number, string kicker, string text)
    {
        Number = number;
        Kicker = kicker;
        Text = text;
    }

    public string Number { get; }
    public string Kicker { get; }
    public string Text { get; }
}

public sealed class CompareRowVm
{
    public CompareRowVm(Category category, decimal now, decimal before, decimal scale)
    {
        Name = Money.Upper(category.Name);
        CategoryId = category.Id;
        Now = now;
        Before = before;
        NowBar = scale <= 0 ? 0 : (double)(now / scale);
        BeforeBar = scale <= 0 ? 0 : (double)(before / scale);
        var diff = now - before;
        Delta = before == 0 ? (now == 0 ? "—" : "NEW") : Money.Percent((double)(diff / before), true);
        IsUp = diff > 0;
        Tint = FauveBank.Controls.Ink.B(category.Color);
    }

    public string Name { get; }
    public string CategoryId { get; }
    public decimal Now { get; }
    public decimal Before { get; }
    public double NowBar { get; }
    public double BeforeBar { get; }
    public string Delta { get; }
    public bool IsUp { get; }
    public Avalonia.Media.IBrush Tint { get; }
}

public partial class ReviewViewModel : ViewModelBase
{
    private readonly Ledger _ledger;
    private readonly DateTime _first;
    private readonly DateTime _last;
    private DateTime _month;

    public ReviewViewModel(Ledger ledger)
    {
        _ledger = ledger;
        _first = new DateTime(Ledger.Anchor.Year, Ledger.Anchor.Month, 1);
        _last = new DateTime(ledger.Today.Year, ledger.Today.Month, 1);
        // Open on the last complete month: a review of a month that has barely begun says little.
        _month = ledger.Today.Day < 10 && _last > _first ? _last.AddMonths(-1) : _last;
        ledger.Changed += Build;
        Privacy.Changed += Build;
        Build();
    }

    [ObservableProperty] public partial string MonthName { get; set; } = "";
    [ObservableProperty] public partial string Year { get; set; } = "";
    [ObservableProperty] public partial string Issue { get; set; } = "";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial bool CanPrev { get; set; }
    [ObservableProperty] public partial bool CanNext { get; set; }
    [ObservableProperty] public partial string Headline { get; set; } = "";
    [ObservableProperty] public partial string Standfirst { get; set; } = "";
    [ObservableProperty] public partial decimal Spent { get; set; }
    [ObservableProperty] public partial decimal Income { get; set; }
    [ObservableProperty] public partial decimal Saved { get; set; }
    [ObservableProperty] public partial string Rate { get; set; } = "";
    [ObservableProperty] public partial string SpentDelta { get; set; } = "";
    [ObservableProperty] public partial string IncomeDelta { get; set; } = "";
    [ObservableProperty] public partial string SavedDelta { get; set; } = "";
    [ObservableProperty] public partial string RateDelta { get; set; } = "";
    [ObservableProperty] public partial List<ChartPoint> Daily { get; set; } = new();
    [ObservableProperty] public partial string DailyNote { get; set; } = "";
    [ObservableProperty] public partial List<ChartPoint> TrendSpend { get; set; } = new();
    [ObservableProperty] public partial List<ChartPoint> TrendIncome { get; set; } = new();
    [ObservableProperty] public partial List<ChartPoint> TrendSaved { get; set; } = new();
    [ObservableProperty] public partial List<CompareRowVm> Compare { get; set; } = new();
    [ObservableProperty] public partial string CompareTitle { get; set; } = "";
    [ObservableProperty] public partial string PrevLabel { get; set; } = "";
    [ObservableProperty] public partial string ThisLabel { get; set; } = "";
    [ObservableProperty] public partial List<HighlightVm> Highlights { get; set; } = new();
    [ObservableProperty] public partial string NoSpendDays { get; set; } = "0";
    [ObservableProperty] public partial string Purchases { get; set; } = "0";
    [ObservableProperty] public partial decimal PerDay { get; set; }
    [ObservableProperty] public partial TxnRowVm? Biggest { get; set; }
    [ObservableProperty] public partial bool HasBiggest { get; set; }
    [ObservableProperty] public partial string TopMerchant { get; set; } = "";
    [ObservableProperty] public partial string TopMerchantLogo { get; set; } = "";
    [ObservableProperty] public partial decimal TopMerchantAmount { get; set; }
    [ObservableProperty] public partial string TopMerchantNote { get; set; } = "";
    [ObservableProperty] public partial bool HasTopMerchant { get; set; }

    [RelayCommand]
    private void Prev()
    {
        if (_month <= _first) return;
        _month = _month.AddMonths(-1);
        Build();
    }

    [RelayCommand]
    private void Next()
    {
        if (_month >= _last) return;
        _month = _month.AddMonths(1);
        Build();
    }

    private static string Delta(decimal now, decimal before, string versus)
    {
        if (before == 0) return now == 0 ? "LEVEL WITH " + versus : "NEW VS " + versus;
        return Money.Percent((double)((now - before) / Math.Abs(before)), true) + " VS " + versus;
    }

    private void Build()
    {
        var inv = CultureInfo.InvariantCulture;
        var from = _month;
        var to = _month.AddMonths(1);
        var prevFrom = _month.AddMonths(-1);
        var isCurrent = _month == _last;
        var end = isCurrent ? _ledger.Today.AddDays(1) : to;
        var daysElapsed = Math.Max(1, (end - from).Days);
        var hasPrev = _month > _first;
        var versus = Money.Upper(prevFrom.ToString("MMM", inv));

        MonthName = _month.ToString("MMMM", inv);
        Year = _month.ToString("yyyy", inv);
        Issue = "ISSUE " + (((_month.Year - _first.Year) * 12 + _month.Month - _first.Month) + 1).ToString("00", inv);
        Status = isCurrent ? $"IN PROGRESS · DAY {_ledger.Today.Day} OF {DateTime.DaysInMonth(_month.Year, _month.Month)}" : "COMPLETE";
        CanPrev = hasPrev;
        CanNext = _month < _last;

        var spending = _ledger.Spending(from, to).ToList();
        var prevSpending = hasPrev ? _ledger.Spending(prevFrom, from).ToList() : new List<Txn>();
        var spent = -spending.Sum(t => t.Amount);
        var prevSpent = -prevSpending.Sum(t => t.Amount);
        var income = _ledger.Income(from, to);
        var prevIncome = hasPrev ? _ledger.Income(prevFrom, from) : 0;
        var saved = _ledger.Saved(from, to);
        var prevSaved = hasPrev ? _ledger.Saved(prevFrom, from) : 0;
        var rate = income <= 0 ? 0 : (double)(saved / income);
        var prevRate = prevIncome <= 0 ? 0 : (double)(prevSaved / prevIncome);

        Spent = spent;
        Income = income;
        Saved = saved;
        Rate = Money.Percent(rate);
        SpentDelta = hasPrev ? Delta(spent, prevSpent, versus) : "FIRST MONTH ON RECORD";
        IncomeDelta = hasPrev ? Delta(income, prevIncome, versus) : "FIRST MONTH ON RECORD";
        SavedDelta = hasPrev ? Delta(saved, prevSaved, versus) : "FIRST MONTH ON RECORD";
        RateDelta = hasPrev ? Money.Percent(rate - prevRate, true).Replace("%", " PTS") + " VS " + versus : "OF INCOME";

        var net = income - spent;
        Headline = income <= 0 && isCurrent
            ? "Salary has not landed yet. So far the month is all outgoings."
            : net >= 0
                ? $"You kept {M(net)} more than you spent."
                : $"You spent {M(-net)} more than came in.";
        Standfirst = $"{MonthName} {(isCurrent ? "so far" : "in full")}: {M(income)} in, {M(spent)} out, {M(saved)} moved into savings.";

        // Day by day
        var perDay = new decimal[DateTime.DaysInMonth(_month.Year, _month.Month)];
        foreach (var t in spending) perDay[t.When.Day - 1] += -t.Amount;
        Daily = perDay.Select((v, i) => new ChartPoint((i + 1).ToString(inv), (double)v)).ToList();
        var discretionary = spending.Where(t => t.CategoryId != "home").ToList();
        var quiet = Enumerable.Range(0, daysElapsed).Count(i => !discretionary.Any(t => t.When.Day == i + 1));
        NoSpendDays = quiet.ToString(inv);
        Purchases = spending.Count.ToString(inv);
        PerDay = -Math.Round(spent / daysElapsed, 2);
        var peak = Array.IndexOf(perDay, perDay.Max());
        DailyNote = spent <= 0 ? "Nothing spent yet."
            : $"The heaviest day was the {Ordinal(peak + 1)}, at {M(perDay[peak])}. {quiet} {(quiet == 1 ? "day" : "days")} passed without a discretionary purchase.";

        // Six-month trend ending on this month
        var spend = new List<ChartPoint>();
        var inc = new List<ChartPoint>();
        var sav = new List<ChartPoint>();
        for (var i = 5; i >= 0; i--)
        {
            var m = _month.AddMonths(-i);
            if (m < _first) continue;
            var label = Money.Upper(m.ToString("MMM", inv));
            spend.Add(new ChartPoint(label, (double)-_ledger.Spending(m, m.AddMonths(1)).Sum(t => t.Amount)));
            inc.Add(new ChartPoint(label, (double)_ledger.Income(m, m.AddMonths(1))));
            sav.Add(new ChartPoint(label, (double)Math.Max(0, _ledger.Saved(m, m.AddMonths(1)))));
        }
        TrendSpend = spend;
        TrendIncome = inc;
        TrendSaved = sav;

        // Category comparison
        var now = spending.GroupBy(t => t.CategoryId).ToDictionary(g => g.Key, g => -g.Sum(t => t.Amount));
        var before = prevSpending.GroupBy(t => t.CategoryId).ToDictionary(g => g.Key, g => -g.Sum(t => t.Amount));
        var cats = Categories.Spending()
            .Select(c => (Cat: c, Now: now.GetValueOrDefault(c.Id), Before: before.GetValueOrDefault(c.Id)))
            .Where(x => x.Now > 0 || x.Before > 0)
            .OrderByDescending(x => x.Now).ToList();
        var scale = cats.Count == 0 ? 0 : cats.Max(x => Math.Max(x.Now, x.Before));
        Compare = cats.Select(x => new CompareRowVm(x.Cat, x.Now, x.Before, scale)).ToList();
        ThisLabel = Money.Upper(_month.ToString("MMM", inv));
        PrevLabel = hasPrev ? versus : "—";
        CompareTitle = hasPrev ? $"{ThisLabel} AGAINST {PrevLabel}" : ThisLabel;

        // Biggest purchase and favourite merchant
        var biggest = discretionary.OrderBy(t => t.Amount).FirstOrDefault();
        Biggest = biggest is null ? null : new TxnRowVm(biggest, _ledger);
        HasBiggest = biggest is not null;
        var top = discretionary.GroupBy(t => t.MerchantId).OrderByDescending(g => g.Count()).ThenBy(g => g.Sum(t => t.Amount)).FirstOrDefault();
        HasTopMerchant = top is not null;
        if (top is not null)
        {
            TopMerchant = top.First().Title;
            TopMerchantLogo = top.Key;
            TopMerchantAmount = top.Sum(t => t.Amount);
            TopMerchantNote = Money.Upper($"{top.Count()} {(top.Count() == 1 ? "visit" : "visits")} · most visited");
        }

        // Personalised notes
        var notes = new List<(string Kicker, string Text)>();
        var movers = cats.Where(x => x.Before >= 40 || x.Now >= 40).Select(x => (x.Cat, Diff: x.Now - x.Before)).ToList();
        if (hasPrev && movers.Count > 0)
        {
            var up = movers.OrderByDescending(x => x.Diff).First();
            var down = movers.OrderBy(x => x.Diff).First();
            if (up.Diff > 15) notes.Add(("ROSE MOST", $"{up.Cat.Name} rose by {M(up.Diff)} on {prevFrom.ToString("MMMM", inv)}."));
            if (down.Diff < -15) notes.Add(("FELL MOST", $"{down.Cat.Name} fell by {M(-down.Diff)}. That is the month's best saving."));
        }
        var trip = SeedData.Trips.FirstOrDefault(t => t.Start < to && t.End >= from && t.Start <= _ledger.Today);
        if (trip is not null)
        {
            var cost = -_ledger.Txns.Where(t => t.AccountId == "credit" && t.When.Date >= trip.Start && t.When.Date <= trip.End && t.Amount < 0).Sum(t => t.Amount);
            notes.Add(("AWAY", $"{(trip.End - trip.Start).Days + 1} days in {trip.City} came to {M(cost)} on the credit card."));
        }
        if (biggest is not null)
            notes.Add(("LARGEST PURCHASE", $"{biggest.Title} on the {Ordinal(biggest.When.Day)}: {M(-biggest.Amount, true)}."));
        var extra = _ledger.Txns.Where(t => t.CategoryId == "income" && t.When >= from && t.When < to && t.MerchantId != "fauve"
                                            && !(t.MerchantId == "nordlys" && t.Reference == "Salary") && t.Amount >= 100)
            .OrderByDescending(t => t.Amount).FirstOrDefault();
        if (extra is not null)
            notes.Add(("EXTRA INCOME", $"{extra.Reference ?? extra.Title} brought in {M(extra.Amount)} on top of salary."));
        var interest = _ledger.Txns.Where(t => t.MerchantId == "fauve" && t.When >= from && t.When < to).Sum(t => t.Amount);
        if (interest > 0)
            notes.Add(("INTEREST", $"Your savings earned {M(interest, true)} without you lifting a finger."));
        if (income > 0)
            notes.Add(("SAVINGS RATE", rate >= 0.15
                ? $"You put away {Money.Percent(rate)} of what you earned. Anything above 15% is strong."
                : $"You put away {Money.Percent(rate)} of what you earned. Your usual standing orders aim for about 19%."));
        var subs = -spending.Where(t => t.CategoryId == "subscriptions").Sum(t => t.Amount);
        if (subs > 0)
            notes.Add(("SUBSCRIPTIONS", $"{spending.Count(t => t.CategoryId == "subscriptions")} renewals took {M(subs, true)}. See Recurring to try life without one."));

        Highlights = notes.Take(6).Select((n, i) => new HighlightVm((i + 1).ToString("00", inv), n.Kicker, n.Text)).ToList();
    }

    private static string Ordinal(int day)
    {
        var suffix = day % 100 is 11 or 12 or 13 ? "th" : (day % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return day.ToString(CultureInfo.InvariantCulture) + suffix;
    }
}
