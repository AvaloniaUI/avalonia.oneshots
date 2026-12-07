using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FauveBank.Controls;
using FauveBank.Models;
using FauveBank.Services;

namespace FauveBank.ViewModels;

public partial class AccountCardVm : ObservableObject
{
    public AccountCardVm(Account account, decimal balance)
    {
        Account = account;
        Balance = balance;
    }

    public Account Account { get; }
    public string Name => Account.Name;
    public string KindLabel => Account.KindLabel;
    public string Tagline => Account.Tagline;
    public string Last4 => "•• " + Account.Last4;
    public int Style => Account.Style;
    public bool IsLight => Account.Style is 2 or 3;

    [ObservableProperty]
    public partial decimal Balance { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public partial class OverviewViewModel : ViewModelBase
{
    private const int Samples = 72;
    private readonly Ledger _ledger;
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _timer;
    private readonly List<(DateTime Date, double Value)> _points = new();
    private double[] _from = new double[Samples];
    private double[] _to = new double[Samples];
    private double[] _now = new double[Samples];
    private double _fromMin, _fromMax, _toMin, _toMax;
    private DateTime _morphStart;
    private bool _first = true;

    public OverviewViewModel(Ledger ledger, MainViewModel main)
    {
        _ledger = ledger;
        _main = main;
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(16), DispatcherPriority.Render, Tick);
        Ranges = new List<ChipVm>
        {
            new("daily", "DAILY", false, OnRange),
            new("weekly", "WEEKLY", false, OnRange),
            new("monthly", "MONTHLY", true, OnRange),
            new("annual", "ANNUAL", false, OnRange),
        };
        Accounts = new ObservableCollection<AccountCardVm>(ledger.Accounts.Select(a => new AccountCardVm(a, ledger.Balance(a.Id))));
        ledger.Changed += Refresh;
        Privacy.Changed += Refresh;
        Refresh();
    }

    public List<ChipVm> Ranges { get; }
    public ObservableCollection<AccountCardVm> Accounts { get; }
    private string Range => Ranges.FirstOrDefault(r => r.IsOn)?.Id ?? "monthly";

    [ObservableProperty] public partial AccountCardVm? Selected { get; set; }
    [ObservableProperty] public partial decimal HeroAmount { get; set; }
    [ObservableProperty] public partial string HeroLabel { get; set; } = "";
    [ObservableProperty] public partial string HeroNote { get; set; } = "";
    [ObservableProperty] public partial IBrush AccentBrush { get; set; } = Ink.B(Ink.Violet);
    [ObservableProperty] public partial bool HasSelection { get; set; }
    [ObservableProperty] public partial decimal ChangeAmount { get; set; }
    [ObservableProperty] public partial string ChangeText { get; set; } = "";
    [ObservableProperty] public partial List<ChartPoint> Series { get; set; } = new();
    [ObservableProperty] public partial double AxisMin { get; set; }
    [ObservableProperty] public partial double AxisMax { get; set; } = 1;
    [ObservableProperty] public partial IReadOnlyList<ChartMarker> Markers { get; set; } = Array.Empty<ChartMarker>();
    [ObservableProperty] public partial double CursorFraction { get; set; } = 1;
    [ObservableProperty] public partial double CursorLevel { get; set; } = 0.5;
    [ObservableProperty] public partial string CursorDate { get; set; } = "";
    [ObservableProperty] public partial decimal CursorAmount { get; set; }
    [ObservableProperty] public partial string CursorEvent { get; set; } = "";
    [ObservableProperty] public partial decimal CursorEventAmount { get; set; }
    [ObservableProperty] public partial bool HasCursorEvent { get; set; }
    [ObservableProperty] public partial string TickStart { get; set; } = "";
    [ObservableProperty] public partial string TickMid { get; set; } = "";
    [ObservableProperty] public partial string TickEnd { get; set; } = "";
    [ObservableProperty] public partial string ActivityTitle { get; set; } = "RECENT ACTIVITY";
    [ObservableProperty] public partial List<TxnRowVm> Activity { get; set; } = new();
    [ObservableProperty] public partial List<StatVm> Insights { get; set; } = new();
    [ObservableProperty] public partial string InsightTitle { get; set; } = "";
    [ObservableProperty] public partial string InsightLead { get; set; } = "";

    private void OnRange(ChipVm chip)
    {
        if (!chip.IsOn)
        {
            // one range is always active
            if (Ranges.All(r => !r.IsOn)) chip.IsOn = true;
            return;
        }
        foreach (var r in Ranges)
            if (r != chip && r.IsOn) r.IsOn = false;
        CursorFraction = 1;
        BuildChart();
    }

    partial void OnSelectedChanged(AccountCardVm? value)
    {
        foreach (var a in Accounts) a.IsSelected = a == value;
        HasSelection = value is not null;
        CursorFraction = 1;
        Refresh();
    }

    partial void OnCursorFractionChanged(double value) => UpdateCursor();

    [RelayCommand]
    private void Select(AccountCardVm card) => Selected = Selected == card ? null : card;

    [RelayCommand]
    private void ClearSelection() => Selected = null;

    [RelayCommand]
    private void SeeAll() => _main.ShowTransactionsFor(Selected?.Account.Id);

    private void Refresh()
    {
        foreach (var a in Accounts) a.Balance = _ledger.Balance(a.Account.Id);
        var acct = Selected?.Account;
        var monthStart = new DateTime(_ledger.Today.Year, _ledger.Today.Month, 1);
        var next = monthStart.AddMonths(1);

        if (acct is null)
        {
            HeroAmount = _ledger.TotalAvailable;
            HeroLabel = "TOTAL AVAILABLE";
            HeroNote = $"ACROSS {_ledger.Accounts.Count(a => a.Kind != AccountKind.Credit)} ACCOUNTS · CREDIT USED {M(_ledger.CreditUsed, true)}";
            AccentBrush = Ink.B(Ink.Violet);
            ActivityTitle = "RECENT ACTIVITY";
            Activity = Lists.Rows(_ledger.Txns.Where(t => t.CategoryId != "transfer"), _ledger, 7);
            InsightTitle = "THIS MONTH";
            var spent = -_ledger.Spending(monthStart, next).Sum(t => t.Amount);
            var income = _ledger.Income(monthStart, next);
            var saved = _ledger.Saved(monthStart, next);
            InsightLead = income > 0
                ? $"You have kept {Money.Percent((double)((income - spent) / income))} of what came in."
                : "Salary lands on the 25th.";
            Insights = new List<StatVm>
            {
                new("SPENT", spent, "Purchases, bills and payments"),
                new("RECEIVED", income, "Salary, invoices, interest"),
                new("MOVED TO SAVINGS", saved, "Into Reserve and Horizon"),
            };
        }
        else
        {
            var bal = _ledger.Balance(acct.Id);
            AccentBrush = Ink.B(acct.Accent);
            ActivityTitle = Money.Upper(acct.Name) + " ACTIVITY";
            Activity = Lists.Rows(_ledger.Txns.Where(t => t.AccountId == acct.Id), _ledger, 7);
            InsightTitle = Money.Upper(acct.Name) + " INSIGHTS";
            var mine = _ledger.Txns.Where(t => t.AccountId == acct.Id).ToList();
            switch (acct.Kind)
            {
                case AccountKind.Credit:
                {
                    HeroAmount = Math.Max(0, -bal);
                    HeroLabel = "OWED ON " + Money.Upper(acct.Name);
                    HeroNote = Money.Upper(acct.Iban);
                    var due = new DateTime(_ledger.Today.Year, _ledger.Today.Month, 20);
                    if (due <= _ledger.Today) due = due.AddMonths(1);
                    InsightLead = $"Cleared in full from Everyday on {Money.DayShort(due)}.";
                    Insights = new List<StatVm>
                    {
                        new("AVAILABLE CREDIT", acct.CreditLimit + bal, "Of a " + Money.Format(acct.CreditLimit, cents: false) + " limit"),
                        new("UTILISATION", Money.Percent((double)(Math.Max(0, -bal) / acct.CreditLimit)), "Under 30% keeps your score calm"),
                        new("CHARGED THIS MONTH", -mine.Where(t => t.Amount < 0 && t.When >= monthStart).Sum(t => t.Amount), "Since the 1st"),
                    };
                    break;
                }
                case AccountKind.Savings:
                {
                    HeroAmount = bal;
                    HeroLabel = Money.Upper(acct.Name) + " BALANCE";
                    HeroNote = Money.Upper(acct.Iban) + " · " + Money.Upper(acct.Tagline);
                    var yearAgo = _ledger.Today.AddYears(-1);
                    var interest = mine.Where(t => t.MerchantId == "fauve" && t.When >= yearAgo).Sum(t => t.Amount);
                    var pots = _ledger.Goals.Where(g => g.AccountId == acct.Id).Sum(g => g.Saved);
                    InsightLead = $"{_ledger.Goals.Count(g => g.AccountId == acct.Id)} goal pots live in this account.";
                    Insights = new List<StatVm>
                    {
                        new("INTEREST · 12 MONTHS", interest, Money.Percent((double)acct.Rate) + " AER, paid monthly"),
                        new("IN GOAL POTS", pots, "Earmarked for your goals"),
                        new("UNALLOCATED", Math.Max(0, bal - pots), "Free to assign or move"),
                    };
                    break;
                }
                default:
                {
                    HeroAmount = bal;
                    HeroLabel = Money.Upper(acct.Name) + " BALANCE";
                    HeroNote = Money.Upper(acct.Iban);
                    var from30 = _ledger.Today.AddDays(-30);
                    var out30 = -mine.Where(t => t.Amount < 0 && t.CategoryId != "transfer" && t.When >= from30).Sum(t => t.Amount);
                    var top = mine.Where(t => t.Amount < 0 && t.CategoryId != "transfer" && t.When >= from30)
                        .GroupBy(t => t.Title).OrderBy(g => g.Sum(t => t.Amount)).FirstOrDefault();
                    InsightLead = top is null ? "No spending in the last 30 days." : $"{top.Key} took the most from this account lately.";
                    Insights = new List<StatVm>
                    {
                        new("OUT THIS MONTH", -mine.Where(t => t.Amount < 0 && t.When >= monthStart).Sum(t => t.Amount), "Including transfers"),
                        new("IN THIS MONTH", mine.Where(t => t.Amount > 0 && t.When >= monthStart).Sum(t => t.Amount), "Including transfers"),
                        new("DAILY AVERAGE", Math.Round(out30 / 30m, 2), "Spending over 30 days"),
                    };
                    break;
                }
            }
        }

        BuildChart();
    }

    private void BuildChart()
    {
        var acct = Selected?.Account;
        var daily = _ledger.Daily(acct?.Id);
        var sign = acct?.Kind == AccountKind.Credit ? -1.0 : 1.0;
        var n = daily.Length;
        _points.Clear();
        DateTime DateAt(int i) => Ledger.Anchor.AddDays(i);
        void Push(int i) => _points.Add((DateAt(i), sign * (double)daily[i]));

        string span;
        switch (Range)
        {
            case "daily":
                for (var i = Math.Max(0, n - 30); i < n; i++) Push(i);
                span = "30 DAYS";
                break;
            case "weekly":
                for (var k = 26; k >= 0; k--)
                {
                    var i = n - 1 - k * 7;
                    if (i >= 0) Push(i);
                }
                span = "26 WEEKS";
                break;
            case "annual":
                for (var i = 0; i < n; i++) Push(i);
                span = "SINCE " + Money.Upper(Ledger.Anchor.ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture));
                break;
            default:
                var m = new DateTime(_ledger.Today.Year, _ledger.Today.Month, 1).AddMonths(-12);
                for (var k = 0; k < 12; k++)
                {
                    var end = m.AddMonths(k + 1).AddDays(-1);
                    var i = (end - Ledger.Anchor).Days;
                    if (i >= 0 && i < n) Push(i);
                }
                Push(n - 1);
                span = "12 MONTHS";
                break;
        }

        if (_points.Count < 2) _points.Insert(0, (_points[0].Date.AddDays(-1), _points[0].Value));

        var first = _points[0].Value;
        var last = _points[^1].Value;
        ChangeAmount = (decimal)(last - first);
        ChangeText = (Math.Abs(first) > 0.01 ? Money.Percent((last - first) / Math.Abs(first), true) : "") + " OVER " + span;
        TickStart = Money.Upper(Money.Day(_points[0].Date));
        TickMid = Money.Upper(Money.Day(_points[_points.Count / 2].Date));
        TickEnd = Money.Upper(Money.Day(_points[^1].Date));

        // resample to a fixed count so one range can morph into the next
        var target = new double[Samples];
        for (var s = 0; s < Samples; s++)
        {
            var x = s / (double)(Samples - 1) * (_points.Count - 1);
            var i0 = (int)Math.Floor(x);
            var i1 = Math.Min(_points.Count - 1, i0 + 1);
            target[s] = _points[i0].Value + (_points[i1].Value - _points[i0].Value) * (x - i0);
        }

        var min = target.Min();
        var max = target.Max();
        var pad = Math.Max(1, (max - min) * 0.14);
        _toMin = min - pad;
        _toMax = max + pad;
        _to = target;

        if (_first)
        {
            _first = false;
            _now = (double[])target.Clone();
            AxisMin = _toMin;
            AxisMax = _toMax;
            Publish();
        }
        else
        {
            _from = (double[])_now.Clone();
            _fromMin = AxisMin;
            _fromMax = AxisMax;
            _morphStart = DateTime.UtcNow;
            _timer.Start();
        }

        BuildMarkers();
        UpdateCursor();
    }

    private void Tick(object? sender, EventArgs e)
    {
        var t = Math.Min(1, (DateTime.UtcNow - _morphStart).TotalMilliseconds / 560.0);
        var k = 1 - Math.Pow(1 - t, 3);
        for (var i = 0; i < Samples; i++) _now[i] = _from[i] + (_to[i] - _from[i]) * k;
        AxisMin = _fromMin + (_toMin - _fromMin) * k;
        AxisMax = _fromMax + (_toMax - _fromMax) * k;
        Publish();
        if (t >= 1) _timer.Stop();
    }

    private void Publish()
    {
        var list = new List<ChartPoint>(Samples);
        for (var i = 0; i < Samples; i++) list.Add(new ChartPoint(i.ToString(), _now[i]));
        Series = list;
    }

    private IEnumerable<LedgerEvent> RangeEvents()
    {
        var acct = Selected?.Account;
        var start = _points[0].Date;
        return _ledger.Events.Where(ev => ev.Date > start && ev.Date <= _points[^1].Date
                                         && (acct is null ? ev.AccountId != "credit" || ev.Weight >= 5 : ev.AccountId == acct.Id));
    }

    private double LevelOf(double value) => _toMax - _toMin < 0.0001 ? 0.5 : (value - _toMin) / (_toMax - _toMin);

    private int IndexFor(DateTime date)
    {
        for (var i = 0; i < _points.Count; i++)
            if (_points[i].Date >= date) return i;
        return _points.Count - 1;
    }

    private void BuildMarkers()
    {
        var list = new List<ChartMarker>();
        var taken = new HashSet<int>();
        foreach (var ev in RangeEvents().OrderByDescending(e => e.Weight).ThenByDescending(e => Math.Abs(e.Amount)))
        {
            var i = IndexFor(ev.Date);
            if (!taken.Add(i)) continue;
            list.Add(new ChartMarker { X = i / (double)(_points.Count - 1), Y = LevelOf(_points[i].Value), Positive = ev.Amount > 0 });
            if (list.Count >= 7) break;
        }
        Markers = list;
    }

    private void UpdateCursor()
    {
        if (_points.Count == 0) return;
        var i = (int)Math.Round(Math.Clamp(CursorFraction, 0, 1) * (_points.Count - 1));
        var p = _points[i];
        CursorDate = Money.Upper(Money.Day(p.Date));
        CursorAmount = (decimal)p.Value;
        CursorLevel = LevelOf(p.Value);

        var from = i == 0 ? p.Date.AddDays(-1) : _points[i - 1].Date;
        var ev = RangeEvents().Where(e => e.Date > from && e.Date <= p.Date)
            .OrderByDescending(e => e.Weight).ThenByDescending(e => Math.Abs(e.Amount)).FirstOrDefault();
        HasCursorEvent = ev is not null;
        CursorEvent = ev is null ? "" : Money.Upper(ev.Title) + " · " + Money.Upper(Money.DayShort(ev.Date));
        CursorEventAmount = ev?.Amount ?? 0;
    }
}
