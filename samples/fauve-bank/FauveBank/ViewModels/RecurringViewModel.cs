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

public sealed class CalEventVm
{
    public CalEventVm(string title, decimal amount, decimal cashEffect, string logoKey, string kind, string color, string account, string? scheduledId = null)
    {
        Title = title;
        Amount = amount;
        CashEffect = cashEffect;
        LogoKey = logoKey;
        Kind = kind;
        Tint = Ink.B(color);
        Fore = Ink.B(color is "#C6F432" or "#B79CFF" or "#FFB21F" or "#FF8FD6" ? Ink.Aubergine : Ink.Paper);
        Account = account;
        ScheduledId = scheduledId;
        Short = title.Length > 13 ? title[..12].TrimEnd() + "…" : title;
    }

    public string Title { get; }
    public string Short { get; }
    public decimal Amount { get; }
    public decimal CashEffect { get; }
    public string LogoKey { get; }
    public string Kind { get; }
    public IBrush Tint { get; }
    public IBrush Fore { get; }
    public string Account { get; }
    public string? ScheduledId { get; }
    public bool CanCancel => ScheduledId is not null;
}

public partial class CalDayVm : ObservableObject
{
    public CalDayVm(DateTime date, int index, bool isToday)
    {
        Date = date;
        Index = index;
        IsToday = isToday;
        DayNum = date.Day.ToString("00", CultureInfo.InvariantCulture);
        Weekday = Money.Upper(date.ToString("ddd", CultureInfo.InvariantCulture));
        MonthTag = index == 0 || date.Day == 1 ? Money.Upper(date.ToString("MMM", CultureInfo.InvariantCulture)) : "";
        IsWeekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
    }

    public DateTime Date { get; }
    public int Index { get; }
    public bool IsToday { get; }
    public string DayNum { get; }
    public string Weekday { get; }
    public string MonthTag { get; }
    public bool IsWeekend { get; }
    public List<CalEventVm> Events { get; } = new();
    public bool HasEvents => Events.Count > 0;
    public decimal Projected { get; set; }
    public double Bar { get; set; }
    public bool IsLowest { get; set; }

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public partial class CommitVm : ObservableObject
{
    private readonly Action _changed;

    public CommitVm(Rule rule, Ledger ledger, Action changed)
    {
        Rule = rule;
        _changed = changed;
        Title = rule.Title;
        LogoKey = rule.MerchantId;
        Amount = Ledger.RuleAmount(rule, ledger.Today);
        Yearly = Amount * 12;
        Kind = rule.Kind switch
        {
            RuleKind.Salary => "SALARY",
            RuleKind.Saving => "SAVING",
            RuleKind.Subscription => "RENEWAL",
            _ => "BILL"
        };
        var next = ledger.Upcoming(ledger.Today, 62).Where(u => u.Rule == rule).Select(u => (DateTime?)u.Date).FirstOrDefault();
        Sub = Money.Upper($"Day {rule.Day} · {ledger.Account(rule.AccountId).Name}" + (next is { } d ? $" · next {Money.DayShort(d)}" : ""));
        CanToggle = rule.Kind != RuleKind.Salary;
        IsOn = true;
    }

    public Rule Rule { get; }
    public string Title { get; }
    public string LogoKey { get; }
    public decimal Amount { get; }
    public decimal Yearly { get; }
    public string Kind { get; }
    public string Sub { get; }
    public bool CanToggle { get; }

    [ObservableProperty] public partial bool IsOn { get; set; }

    partial void OnIsOnChanged(bool value) => _changed();
}

public partial class RecurringViewModel : ViewModelBase
{
    private const int Horizon = 45;
    private readonly Ledger _ledger;
    private bool _building;

    public RecurringViewModel(Ledger ledger)
    {
        _ledger = ledger;
        _building = true;
        Commitments = ledger.Rules.Where(r => r.Kind != RuleKind.Funding).Select(r => new CommitVm(r, ledger, Build)).ToList();
        Options = new List<ChipVm> { new("daily", "INCLUDE DAY-TO-DAY SPENDING", true, _ => Build()) };
        _building = false;
        ledger.Changed += Build;
        Privacy.Changed += Notes;
        Build();
    }

    public List<CommitVm> Commitments { get; }
    public List<ChipVm> Options { get; }

    [ObservableProperty] public partial List<CalDayVm> Days { get; set; } = new();
    [ObservableProperty] public partial List<ChartPoint> Projection { get; set; } = new();
    [ObservableProperty] public partial double AxisMin { get; set; }
    [ObservableProperty] public partial double AxisMax { get; set; } = 1;
    [ObservableProperty] public partial IReadOnlyList<ChartMarker> Markers { get; set; } = Array.Empty<ChartMarker>();
    [ObservableProperty] public partial double CursorFraction { get; set; }
    [ObservableProperty] public partial double CursorLevel { get; set; } = 0.5;
    [ObservableProperty] public partial CalDayVm? SelectedDay { get; set; }
    [ObservableProperty] public partial string SelectedTitle { get; set; } = "";
    [ObservableProperty] public partial decimal SelectedProjected { get; set; }
    [ObservableProperty] public partial List<CalEventVm> SelectedEvents { get; set; } = new();
    [ObservableProperty] public partial bool SelectedEmpty { get; set; }
    [ObservableProperty] public partial decimal NowBalance { get; set; }
    [ObservableProperty] public partial decimal Incoming { get; set; }
    [ObservableProperty] public partial decimal Outgoing { get; set; }
    [ObservableProperty] public partial decimal Lowest { get; set; }
    [ObservableProperty] public partial string LowestNote { get; set; } = "";
    [ObservableProperty] public partial decimal EndBalance { get; set; }
    [ObservableProperty] public partial string EndNote { get; set; } = "";
    [ObservableProperty] public partial decimal YearlySubscriptions { get; set; }
    [ObservableProperty] public partial decimal MonthlyCommitted { get; set; }
    [ObservableProperty] public partial string WhatIf { get; set; } = "";
    [ObservableProperty] public partial bool HasWhatIf { get; set; }
    [ObservableProperty] public partial string DailyNote { get; set; } = "";
    [ObservableProperty] public partial string RangeStart { get; set; } = "";
    [ObservableProperty] public partial string RangeEnd { get; set; } = "";

    partial void OnCursorFractionChanged(double value)
    {
        if (_building || Days.Count == 0) return;
        var i = (int)Math.Round(Math.Clamp(value, 0, 1) * (Days.Count - 1));
        if (SelectedDay?.Index != i) Select(Days[i], false);
    }

    [RelayCommand]
    private void PickDay(CalDayVm day) => Select(day, true);

    [RelayCommand]
    private void CancelScheduled(CalEventVm ev)
    {
        if (ev.ScheduledId is not null) _ledger.CancelScheduled(ev.ScheduledId);
    }

    [RelayCommand]
    private void Restore()
    {
        _building = true;
        foreach (var c in Commitments) c.IsOn = true;
        _building = false;
        Build();
    }

    private void Select(CalDayVm day, bool moveCursor)
    {
        foreach (var d in Days) d.IsSelected = d == day;
        SelectedDay = day;
        SelectedTitle = Money.Upper(day.Date.ToString("dddd d MMMM", CultureInfo.InvariantCulture));
        SelectedProjected = day.Projected;
        SelectedEvents = day.Events;
        SelectedEmpty = day.Events.Count == 0;
        CursorLevel = AxisMax <= AxisMin ? 0.5 : Math.Clamp(((double)day.Projected - AxisMin) / (AxisMax - AxisMin), 0, 1);
        if (moveCursor && Days.Count > 1)
        {
            _building = true;
            CursorFraction = day.Index / (double)(Days.Count - 1);
            _building = false;
        }
    }

    private bool IsCash(string id) => _ledger.IsAccount(id) && _ledger.Account(id).Kind == AccountKind.Current;

    private decimal TypicalDaily()
    {
        var from = _ledger.Today.AddDays(-90);
        var sum = _ledger.Txns.Where(t => t.Amount < 0 && t.When >= from && IsCash(t.AccountId)
                                          && Categories.Get(t.CategoryId).IsSpend
                                          && !t.Method.StartsWith("Direct debit", StringComparison.Ordinal)
                                          && !t.Method.StartsWith("Standing order", StringComparison.Ordinal)
                                          && t.Amount > -400)
            .Sum(t => -t.Amount);
        return Math.Round(sum / 90m, 2);
    }

    private void Build()
    {
        if (_building) return;
        _building = true;

        var today = _ledger.Today;
        var keep = SelectedDay?.Date;
        var off = Commitments.Where(c => !c.IsOn).Select(c => c.Rule.Id).ToHashSet();
        var days = new List<CalDayVm>(Horizon + 1);
        for (var i = 0; i <= Horizon; i++) days.Add(new CalDayVm(today.AddDays(i), i, i == 0));

        // Standing rules
        var creditAccrual = new decimal[Horizon + 1];
        foreach (var (date, rule, amount) in _ledger.Upcoming(today, Horizon))
        {
            if (rule.Kind == RuleKind.Funding || off.Contains(rule.Id)) continue;
            var day = days[(date - today).Days];
            var account = Money.Upper(_ledger.Account(rule.AccountId).Name);
            switch (rule.Kind)
            {
                case RuleKind.Salary:
                    day.Events.Add(new CalEventVm(rule.Title, amount, amount, rule.MerchantId, "SALARY", "#C6F432", account));
                    break;
                case RuleKind.Saving:
                    day.Events.Add(new CalEventVm(rule.Title, amount, amount, rule.MerchantId, "SAVING", "#B79CFF", account));
                    break;
                default:
                    var onCredit = rule.AccountId == "credit";
                    if (onCredit) creditAccrual[day.Index] += -amount;
                    day.Events.Add(new CalEventVm(rule.Title, amount, onCredit ? 0 : amount, rule.MerchantId,
                        rule.Kind == RuleKind.Subscription ? "RENEWAL" : "BILL",
                        rule.Kind == RuleKind.Subscription ? "#FF8FD6" : "#6A2BFF", account));
                    break;
            }
        }

        // Scheduled payments
        foreach (var s in _ledger.ScheduledPayments)
        {
            var i = (s.Date - today).Days;
            if (i < 1 || i > Horizon) continue;
            var effect = (s.ToAccountId is not null && IsCash(s.ToAccountId) ? s.Amount : 0) - (IsCash(s.FromId) ? s.Amount : 0);
            var title = s.ToAccountId is not null ? "To " + _ledger.Account(s.ToAccountId).Name : _ledger.Recipient(s.RecipientId ?? "")?.Name ?? "Payment";
            var logo = s.ToAccountId is not null ? "acct:" + s.ToAccountId : "rcp:" + s.RecipientId;
            days[i].Events.Add(new CalEventVm(title, -s.Amount, effect, logo, "SCHEDULED", "#2B0F3A", Money.Upper(_ledger.Account(s.FromId).Name), s.Id));
        }

        // The credit card is settled from Everyday on the 20th
        var owed = _ledger.CreditUsed;
        for (var i = 1; i <= Horizon; i++)
        {
            owed += creditAccrual[i];
            if (days[i].Date.Day != 20 || owed <= 0) continue;
            days[i].Events.Add(new CalEventVm("Credit card settlement", -owed, -owed, "acct:credit", "CARD", "#FF6A4D", "EVERYDAY"));
            owed = 0;
        }

        // Projection
        var daily = Options[0].IsOn ? TypicalDaily() : 0m;
        var balance = _ledger.Accounts.Where(a => a.Kind == AccountKind.Current).Sum(a => _ledger.Balance(a.Id));
        NowBalance = balance;
        decimal incoming = 0, outgoing = 0;
        var points = new List<ChartPoint>(Horizon + 1);
        foreach (var day in days)
        {
            if (day.Index > 0)
            {
                foreach (var e in day.Events)
                {
                    balance += e.CashEffect;
                    if (e.CashEffect > 0) incoming += e.CashEffect;
                    else outgoing += -e.CashEffect;
                }
                balance -= daily;
            }
            day.Projected = Math.Round(balance, 2);
            points.Add(new ChartPoint(Money.DayShort(day.Date), (double)day.Projected));
        }

        var min = days.Min(d => d.Projected);
        var max = days.Max(d => d.Projected);
        var lowest = days.First(d => d.Projected == min);
        lowest.IsLowest = true;
        var pad = Math.Max(200, (double)(max - min) * 0.14);
        AxisMin = Math.Floor(((double)min - pad) / 100) * 100;
        AxisMax = Math.Ceiling(((double)max + pad) / 100) * 100;
        foreach (var d in days) d.Bar = 6 + 46 * Math.Clamp(((double)d.Projected - AxisMin) / (AxisMax - AxisMin), 0, 1);

        Markers = days.Where(d => d.Events.Any(e => Math.Abs(e.CashEffect) >= 300))
            .Select(d => new ChartMarker
            {
                X = d.Index / (double)Horizon,
                Y = Math.Clamp(((double)d.Projected - AxisMin) / (AxisMax - AxisMin), 0, 1),
                Positive = d.Events.Sum(e => e.CashEffect) > 0
            }).ToList();

        Days = days;
        Projection = points;
        Incoming = incoming;
        Outgoing = outgoing + daily * Horizon;
        Lowest = min;
        EndBalance = days[^1].Projected;
        RangeStart = Money.Upper(Money.DayShort(days[0].Date));
        RangeEnd = Money.Upper(Money.DayShort(days[^1].Date));
        _lowestDate = lowest.Date;
        _daily = daily;

        var subs = Commitments.Where(c => c.IsOn && c.Rule.Kind == RuleKind.Subscription).Sum(c => -c.Amount);
        YearlySubscriptions = subs * 12;
        MonthlyCommitted = Commitments.Where(c => c.IsOn && c.Rule.Kind is RuleKind.Bill or RuleKind.Subscription).Sum(c => c.Amount);
        _whatIf = Commitments.Where(c => !c.IsOn).Sum(c => -c.Yearly);
        _whatIfCount = Commitments.Count(c => !c.IsOn);
        Notes();

        _building = false;
        Select(days.FirstOrDefault(d => d.Date == keep) ?? days.FirstOrDefault(d => d.Index > 0 && d.HasEvents) ?? days[0], true);
    }

    private DateTime _lowestDate;
    private decimal _daily;
    private decimal _whatIf;
    private int _whatIfCount;

    private void Notes()
    {
        LowestNote = Money.Upper("On " + Money.DayShort(_lowestDate));
        EndNote = Money.Upper("Projected · " + RangeEnd);
        DailyNote = _daily > 0
            ? $"Day-to-day spending is estimated at {M(_daily, true)} a day, your average over the last 90 days."
            : "Showing committed payments only. Day-to-day spending is left out.";
        HasWhatIf = _whatIfCount > 0;
        WhatIf = _whatIfCount == 0 ? ""
            : $"Without {(_whatIfCount == 1 ? "that commitment" : "those " + _whatIfCount + " commitments")} you would keep {M(_whatIf)} a year.";
    }
}
