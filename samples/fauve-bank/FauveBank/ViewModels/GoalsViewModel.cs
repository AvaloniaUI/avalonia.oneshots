using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FauveBank.Models;
using FauveBank.Services;

namespace FauveBank.ViewModels;

public partial class GoalVm : ObservableObject
{
    public GoalVm(Goal goal)
    {
        Goal = goal;
        Sync();
    }

    public Goal Goal { get; }
    public string Name => Goal.Name;
    public GoalKind Kind => Goal.Kind;
    public string KindLabel => Goal.Kind switch
    {
        GoalKind.Travel => "TRAVEL",
        GoalKind.Home => "NEW HOME",
        GoalKind.Emergency => "EMERGENCY",
        _ => "PURCHASE"
    };

    [ObservableProperty] public partial decimal Saved { get; set; }
    [ObservableProperty] public partial decimal Target { get; set; }
    [ObservableProperty] public partial double Progress { get; set; }
    [ObservableProperty] public partial string Percent { get; set; } = "";
    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool IsComplete { get; set; }

    public void Sync()
    {
        Saved = Goal.Saved;
        Target = Goal.Target;
        Progress = Goal.Target <= 0 ? 0 : Math.Clamp((double)(Goal.Saved / Goal.Target), 0, 1);
        Percent = Math.Floor(Progress * 100).ToString("0", CultureInfo.InvariantCulture);
        IsComplete = Goal.Saved >= Goal.Target;
    }
}

public sealed class SourceVm
{
    public SourceVm(string id, string label, decimal available)
    {
        Id = id;
        Label = label;
        Available = available;
    }

    public string Id { get; }
    public string Label { get; }
    public decimal Available { get; }
}

public partial class GoalsViewModel : ViewModelBase
{
    private readonly Ledger _ledger;

    public GoalsViewModel(Ledger ledger)
    {
        _ledger = ledger;
        Goals = new ObservableCollection<GoalVm>(ledger.Goals.Select(g => new GoalVm(g)));
        AmountChips = new List<ChipVm>
        {
            new("50", "€50", false, OnAmountChip), new("100", "€100", true, OnAmountChip),
            new("250", "€250", false, OnAmountChip), new("500", "€500", false, OnAmountChip),
            new("1000", "€1,000", false, OnAmountChip),
        };
        KindChips = new List<ChipVm>
        {
            new("Travel", "TRAVEL", true, OnKindChip), new("Home", "NEW HOME", false, OnKindChip),
            new("Emergency", "EMERGENCY", false, OnKindChip), new("Purchase", "PURCHASE", false, OnKindChip),
        };
        ledger.Changed += Refresh;
        Selected = Goals.FirstOrDefault();
        Refresh();
    }

    public ObservableCollection<GoalVm> Goals { get; }
    public List<ChipVm> AmountChips { get; }
    public List<ChipVm> KindChips { get; }

    [ObservableProperty] public partial GoalVm? Selected { get; set; }
    [ObservableProperty] public partial decimal TotalSaved { get; set; }
    [ObservableProperty] public partial decimal TotalTarget { get; set; }
    [ObservableProperty] public partial decimal Unallocated { get; set; }
    [ObservableProperty] public partial string HeadNote { get; set; } = "";
    [ObservableProperty] public partial List<SourceVm> Sources { get; set; } = new();
    [ObservableProperty] public partial SourceVm? Source { get; set; }
    [ObservableProperty] public partial decimal AllocAmount { get; set; } = 100;
    [ObservableProperty] public partial string Message { get; set; } = "";
    [ObservableProperty] public partial bool HasMessage { get; set; }
    [ObservableProperty] public partial double Monthly { get; set; }
    [ObservableProperty] public partial decimal MonthlyAmount { get; set; }
    [ObservableProperty] public partial string ProjectionDate { get; set; } = "";
    [ObservableProperty] public partial string ProjectionNote { get; set; } = "";
    [ObservableProperty] public partial bool MonthlyDirty { get; set; }
    [ObservableProperty] public partial decimal Remaining { get; set; }
    [ObservableProperty] public partial string SelectedHome { get; set; } = "";
    [ObservableProperty] public partial bool IsCreating { get; set; }
    [ObservableProperty] public partial string NewName { get; set; } = "";
    [ObservableProperty] public partial double NewTarget { get; set; } = 2000;
    [ObservableProperty] public partial double NewMonthly { get; set; } = 150;
    [ObservableProperty] public partial decimal NewTargetAmount { get; set; } = 2000;
    [ObservableProperty] public partial decimal NewMonthlyAmount { get; set; } = 150;
    [ObservableProperty] public partial GoalKind NewKind { get; set; } = GoalKind.Travel;
    [ObservableProperty] public partial double NewPreview { get; set; } = 0.35;
    [ObservableProperty] public partial string NewProjection { get; set; } = "";

    partial void OnSelectedChanged(GoalVm? value)
    {
        foreach (var g in Goals) g.IsSelected = g == value;
        Message = "";
        HasMessage = false;
        if (value is null) return;
        Monthly = (double)value.Goal.Monthly;
        MonthlyDirty = false;
        BuildSources();
        Project();
    }

    partial void OnMonthlyChanged(double value)
    {
        MonthlyAmount = (decimal)Math.Round(value / 25) * 25;
        MonthlyDirty = Selected is not null && MonthlyAmount != Selected.Goal.Monthly;
        Project();
    }

    partial void OnNewTargetChanged(double value)
    {
        NewTargetAmount = (decimal)Math.Round(value / 50) * 50;
        ProjectNew();
    }

    partial void OnNewMonthlyChanged(double value)
    {
        NewMonthlyAmount = (decimal)Math.Round(value / 25) * 25;
        ProjectNew();
    }

    private void OnAmountChip(ChipVm chip)
    {
        if (!chip.IsOn)
        {
            if (AmountChips.All(c => !c.IsOn)) chip.IsOn = true;
            return;
        }
        foreach (var c in AmountChips)
            if (c != chip && c.IsOn) c.IsOn = false;
        AllocAmount = decimal.Parse(chip.Id, CultureInfo.InvariantCulture);
    }

    private void OnKindChip(ChipVm chip)
    {
        if (!chip.IsOn)
        {
            if (KindChips.All(c => !c.IsOn)) chip.IsOn = true;
            return;
        }
        foreach (var c in KindChips)
            if (c != chip && c.IsOn) c.IsOn = false;
        NewKind = Enum.Parse<GoalKind>(chip.Id);
    }

    [RelayCommand]
    private void Pick(GoalVm goal) => Selected = goal;

    [RelayCommand]
    private void Allocate()
    {
        if (Selected is null || Source is null) return;
        var goal = Selected;
        var room = goal.Goal.Target - goal.Goal.Saved;
        if (room <= 0)
        {
            Say("This goal is already complete.");
            return;
        }
        var amount = Math.Min(AllocAmount, room);
        var sourceId = Source.Id;
        var error = _ledger.AllocateToGoal(goal.Goal, amount, sourceId);
        Say(error ?? $"{Money.Format(amount)} added to {goal.Name}.");
    }

    [RelayCommand]
    private void SaveMonthly()
    {
        if (Selected is null) return;
        _ledger.SetGoalMonthly(Selected.Goal, MonthlyAmount);
        MonthlyDirty = false;
        Say($"Monthly plan set to {Money.Format(MonthlyAmount, cents: false)}.");
    }

    [RelayCommand]
    private void StartCreate()
    {
        NewName = "";
        NewTarget = 2000;
        NewMonthly = 150;
        IsCreating = true;
        ProjectNew();
    }

    [RelayCommand]
    private void CancelCreate() => IsCreating = false;

    [RelayCommand]
    private void Create()
    {
        var name = string.IsNullOrWhiteSpace(NewName) ? NewKind switch
        {
            GoalKind.Travel => "Somewhere new",
            GoalKind.Home => "Home fund",
            GoalKind.Emergency => "Rainy days",
            _ => "Something special"
        } : NewName.Trim();
        var goal = _ledger.CreateGoal(name, NewKind, NewTargetAmount, NewMonthlyAmount);
        IsCreating = false;
        Selected = Goals.FirstOrDefault(g => g.Goal == goal);
        Say($"{name} created. Add its first euros below.");
    }

    private void Say(string text)
    {
        Message = text;
        HasMessage = true;
    }

    private void Refresh()
    {
        foreach (var g in _ledger.Goals)
            if (Goals.All(vm => vm.Goal != g)) Goals.Add(new GoalVm(g));
        foreach (var vm in Goals) vm.Sync();
        TotalSaved = _ledger.Goals.Sum(g => g.Saved);
        TotalTarget = _ledger.Goals.Sum(g => g.Target);
        Unallocated = Math.Max(0, _ledger.Unallocated("reserve")) + Math.Max(0, _ledger.Unallocated("horizon"));
        HeadNote = $"{Goals.Count} GOALS · {Money.Percent(TotalTarget == 0 ? 0 : (double)(TotalSaved / TotalTarget))} OF THE WAY";
        BuildSources();
        Project();
    }

    private void BuildSources()
    {
        if (Selected is null) return;
        var keep = Source?.Id;
        var home = _ledger.Account(Selected.Goal.AccountId);
        SelectedHome = "HELD IN " + Money.Upper(home.Name);
        var list = new List<SourceVm> { new(home.Id, home.Name + " · unallocated", Math.Max(0, _ledger.Unallocated(home.Id))) };
        foreach (var a in _ledger.Accounts.Where(a => a.Kind == AccountKind.Current))
            list.Add(new SourceVm(a.Id, a.Name, _ledger.Spendable(a.Id)));
        Sources = list;
        Source = list.FirstOrDefault(s => s.Id == keep) ?? list[0];
    }

    private void Project()
    {
        if (Selected is null) return;
        var goal = Selected.Goal;
        Remaining = Math.Max(0, goal.Target - goal.Saved);
        (ProjectionDate, ProjectionNote) = Projection(Remaining, MonthlyAmount, goal.Monthly);
    }

    private void ProjectNew()
    {
        (NewProjection, _) = Projection(NewTargetAmount, NewMonthlyAmount, NewMonthlyAmount);
        NewPreview = Math.Clamp((double)(NewMonthlyAmount * 6 / Math.Max(1, NewTargetAmount)), 0.08, 1);
    }

    private (string Date, string Note) Projection(decimal remaining, decimal monthly, decimal planned)
    {
        if (remaining <= 0) return ("REACHED", "Nothing left to save. Enjoy it.");
        if (monthly <= 0) return ("NO DATE", "Without a monthly contribution this goal stands still.");
        var months = (int)Math.Ceiling(remaining / monthly);
        var date = new DateTime(_ledger.Today.Year, _ledger.Today.Month, 1).AddMonths(months);
        var label = Money.Upper(date.ToString("MMMM yyyy", CultureInfo.InvariantCulture));
        var span = months == 1 ? "1 month" : months < 24 ? months + " months" : $"{months / 12} years {months % 12} months";
        var note = $"{span} at {Money.Format(monthly, cents: false)} a month.";
        if (planned > 0 && monthly != planned)
        {
            var before = (int)Math.Ceiling(remaining / planned);
            var diff = before - months;
            if (diff > 0) note += $" {diff} {(diff == 1 ? "month" : "months")} sooner than your current plan.";
            else if (diff < 0) note += $" {-diff} {(diff == -1 ? "month" : "months")} later than your current plan.";
        }
        return (label, note);
    }
}
