using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FauveBank.Models;
using FauveBank.Services;

namespace FauveBank.ViewModels;

public partial class RecipientVm : ObservableObject
{
    public RecipientVm(Recipient recipient)
    {
        Recipient = recipient;
    }

    public Recipient Recipient { get; }
    public string LogoKey => "rcp:" + Recipient.Id;
    public string Name => Recipient.Name;
    public string Iban => Recipient.Iban;
    public string Bank => Money.Upper(Recipient.Bank);
    public string Kind => Recipient.Kind;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public partial class AccountOptionVm : ObservableObject
{
    public AccountOptionVm(Account account, decimal available, string caption)
    {
        Account = account;
        Available = available;
        Caption = caption;
    }

    public Account Account { get; }
    public string Id => Account.Id;
    public string Name => Account.Name;
    public string LogoKey => "acct:" + Account.Id;
    public string Caption { get; }

    [ObservableProperty] public partial decimal Available { get; set; }
    [ObservableProperty] public partial bool IsSelected { get; set; }
}

public sealed class ScheduledVm
{
    public ScheduledVm(Scheduled s, Ledger ledger)
    {
        Id = s.Id;
        Amount = -s.Amount;
        var to = s.ToAccountId is not null ? ledger.Account(s.ToAccountId).Name : ledger.Recipient(s.RecipientId ?? "")?.Name ?? "Recipient";
        Title = to;
        LogoKey = s.ToAccountId is not null ? "acct:" + s.ToAccountId : "rcp:" + s.RecipientId;
        Sub = Money.Upper($"{Money.Day(s.Date)} · from {ledger.Account(s.FromId).Name}");
        Reference = s.Reference;
    }

    public string Id { get; }
    public string Title { get; }
    public string Sub { get; }
    public string Reference { get; }
    public string LogoKey { get; }
    public decimal Amount { get; }
}

public partial class TransferViewModel : ViewModelBase
{
    private readonly Ledger _ledger;
    private readonly MainViewModel _main;
    private readonly List<RecipientVm> _allRecipients;

    public TransferViewModel(Ledger ledger, MainViewModel main)
    {
        _ledger = ledger;
        _main = main;
        _allRecipients = ledger.Recipients.Select(r => new RecipientVm(r)).ToList();
        ModeChips = new List<ChipVm>
        {
            new("pay", "PAY SOMEONE", true, OnMode),
            new("own", "BETWEEN MY ACCOUNTS", false, OnMode),
        };
        WhenChips = new List<ChipVm>
        {
            new("0", "NOW", true, OnWhen), new("1", "TOMORROW", false, OnWhen),
            new("7", "IN A WEEK", false, OnWhen), new("month", "1ST OF MONTH", false, OnWhen),
        };
        Keys = new List<string> { "1", "2", "3", "4", "5", "6", "7", "8", "9", ".", "0", "DEL" };
        Quick = new List<string> { "10", "25", "50", "100", "250" };
        ledger.Changed += RefreshAccounts;
        Privacy.Changed += BuildSummary;
        RefreshAccounts();
        Filter();
        UpdateWhen();
    }

    public List<ChipVm> ModeChips { get; }
    public List<ChipVm> WhenChips { get; }
    public List<string> Keys { get; }
    public List<string> Quick { get; }

    /// <summary>Raised when a transfer completes, so the view can play its celebration.</summary>
    public event Action? Completed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWho), nameof(IsAmount), nameof(IsConfirm), nameof(IsDone), nameof(IsEditing), nameof(StepLabel), nameof(CanGoBack))]
    public partial int Step { get; set; }

    public bool IsWho => Step == 0;
    public bool IsAmount => Step == 1;
    public bool IsConfirm => Step == 2;
    public bool IsDone => Step == 3;
    public bool IsEditing => Step < 3;
    public bool CanGoBack => Step is 1 or 2;
    public string StepLabel => Step switch { 0 => "STEP 1 OF 3 · WHO", 1 => "STEP 2 OF 3 · HOW MUCH", 2 => "STEP 3 OF 3 · CONFIRM", _ => "DONE" };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOwn))]
    public partial bool IsPay { get; set; } = true;

    public bool IsOwn => !IsPay;

    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial List<RecipientVm> Recipients { get; set; } = new();
    [ObservableProperty] public partial bool NoRecipients { get; set; }
    [ObservableProperty] public partial RecipientVm? Recipient { get; set; }
    [ObservableProperty] public partial List<AccountOptionVm> FromOptions { get; set; } = new();
    [ObservableProperty] public partial List<AccountOptionVm> ToOptions { get; set; } = new();
    [ObservableProperty] public partial AccountOptionVm? From { get; set; }
    [ObservableProperty] public partial AccountOptionVm? To { get; set; }
    [ObservableProperty] public partial string AmountText { get; set; } = "0";
    [ObservableProperty] public partial decimal Amount { get; set; }
    [ObservableProperty] public partial string Reference { get; set; } = "";
    [ObservableProperty] public partial int DayOffset { get; set; }
    [ObservableProperty] public partial string WhenLabel { get; set; } = "";
    [ObservableProperty] public partial string WhenNote { get; set; } = "";
    [ObservableProperty] public partial string Error { get; set; } = "";
    [ObservableProperty] public partial bool HasError { get; set; }
    [ObservableProperty] public partial string TargetName { get; set; } = "";
    [ObservableProperty] public partial string TargetSub { get; set; } = "";
    [ObservableProperty] public partial string TargetLogo { get; set; } = "";
    [ObservableProperty] public partial string FromName { get; set; } = "";
    [ObservableProperty] public partial decimal FromAfter { get; set; }
    [ObservableProperty] public partial string SummaryWhen { get; set; } = "";
    [ObservableProperty] public partial string SummaryReference { get; set; } = "";
    [ObservableProperty] public partial string AvailableNote { get; set; } = "";
    [ObservableProperty] public partial string DoneTitle { get; set; } = "";
    [ObservableProperty] public partial string DoneDetail { get; set; } = "";
    [ObservableProperty] public partial decimal DoneAmount { get; set; }
    [ObservableProperty] public partial List<ScheduledVm> ScheduledItems { get; set; } = new();
    [ObservableProperty] public partial bool HasScheduled { get; set; }
    [ObservableProperty] public partial string ConfirmLabel { get; set; } = "SEND NOW";

    partial void OnSearchChanged(string value) => Filter();
    partial void OnDayOffsetChanged(int value) => UpdateWhen();

    partial void OnRecipientChanged(RecipientVm? value)
    {
        foreach (var r in _allRecipients) r.IsSelected = r == value;
        ClearError();
    }

    partial void OnFromChanged(AccountOptionVm? value)
    {
        foreach (var o in FromOptions) o.IsSelected = o == value;
        BuildTo();
        ClearError();
        BuildSummary();
    }

    partial void OnToChanged(AccountOptionVm? value)
    {
        foreach (var o in ToOptions) o.IsSelected = o == value;
        ClearError();
    }

    private void OnMode(ChipVm chip)
    {
        if (!chip.IsOn)
        {
            if (ModeChips.All(c => !c.IsOn)) chip.IsOn = true;
            return;
        }
        foreach (var c in ModeChips)
            if (c != chip && c.IsOn) c.IsOn = false;
        IsPay = chip.Id == "pay";
        ClearError();
    }

    private void OnWhen(ChipVm chip)
    {
        if (!chip.IsOn) return;
        foreach (var c in WhenChips)
            if (c != chip && c.IsOn) c.IsOn = false;
        DayOffset = chip.Id == "month"
            ? (new DateTime(_ledger.Today.Year, _ledger.Today.Month, 1).AddMonths(1) - _ledger.Today).Days
            : int.Parse(chip.Id, CultureInfo.InvariantCulture);
    }

    private void Filter()
    {
        var q = Search.Trim();
        Recipients = _allRecipients
            .Where(r => q.Length == 0
                        || r.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || r.Recipient.Bank.Contains(q, StringComparison.OrdinalIgnoreCase)
                        || r.Iban.Replace(" ", "").Contains(q.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
            .ToList();
        NoRecipients = Recipients.Count == 0;
    }

    private void RefreshAccounts()
    {
        var keep = From?.Id;
        FromOptions = _ledger.Accounts.Where(a => a.Kind != AccountKind.Credit)
            .Select(a => new AccountOptionVm(a, _ledger.Spendable(a.Id), a.Kind == AccountKind.Savings ? "UNALLOCATED" : "AVAILABLE"))
            .ToList();
        From = FromOptions.FirstOrDefault(o => o.Id == keep) ?? FromOptions[0];
        ScheduledItems = _ledger.ScheduledPayments.Select(s => new ScheduledVm(s, _ledger)).ToList();
        HasScheduled = ScheduledItems.Count > 0;
    }

    private void BuildTo()
    {
        var keep = To?.Id;
        ToOptions = _ledger.Accounts.Where(a => a.Id != From?.Id)
            .Select(a => new AccountOptionVm(a, a.Kind == AccountKind.Credit ? Math.Max(0, -_ledger.Balance(a.Id)) : _ledger.Balance(a.Id),
                a.Kind == AccountKind.Credit ? "OWED" : "BALANCE"))
            .ToList();
        To = ToOptions.FirstOrDefault(o => o.Id == keep);
    }

    private void UpdateWhen()
    {
        var date = _ledger.Today.AddDays(DayOffset);
        WhenLabel = DayOffset == 0 ? "NOW" : Money.Upper(date.ToString("ddd d MMM", CultureInfo.InvariantCulture));
        WhenNote = DayOffset == 0 ? "Arrives in seconds." : DayOffset == 1 ? "Leaves tomorrow morning." : $"Leaves in {DayOffset} days.";
        ConfirmLabel = DayOffset == 0 ? "SEND NOW" : "SCHEDULE";
        foreach (var c in WhenChips)
        {
            var match = c.Id == "month"
                ? DayOffset == (new DateTime(_ledger.Today.Year, _ledger.Today.Month, 1).AddMonths(1) - _ledger.Today).Days && DayOffset != 1 && DayOffset != 7
                : c.Id == DayOffset.ToString(CultureInfo.InvariantCulture);
            if (c.IsOn != match) c.IsOn = match;
        }
        BuildSummary();
    }

    [RelayCommand] private void PickRecipient(RecipientVm r) => Recipient = r;
    [RelayCommand] private void PickFrom(AccountOptionVm o) => From = o;
    [RelayCommand] private void PickTo(AccountOptionVm o) => To = o;
    [RelayCommand] private void Later() => DayOffset = Math.Min(90, DayOffset + 1);
    [RelayCommand] private void Sooner() => DayOffset = Math.Max(0, DayOffset - 1);

    [RelayCommand]
    private void Key(string key)
    {
        var t = AmountText;
        if (key == "DEL") t = t.Length <= 1 ? "0" : t[..^1];
        else if (key == ".")
        {
            if (!t.Contains('.')) t += ".";
        }
        else
        {
            var dot = t.IndexOf('.');
            if (dot >= 0 && t.Length - dot > 2) return;
            if (dot < 0 && t.Length >= 6) return;
            t = t == "0" ? key : t + key;
        }
        SetAmount(t);
    }

    [RelayCommand]
    private void AddQuick(string value)
    {
        var next = Math.Min(999999m, Amount + decimal.Parse(value, CultureInfo.InvariantCulture));
        SetAmount(next.ToString(next == Math.Floor(next) ? "0" : "0.00", CultureInfo.InvariantCulture));
    }

    private void SetAmount(string text)
    {
        AmountText = text;
        Amount = decimal.TryParse(text.TrimEnd('.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0;
        ClearError();
        BuildSummary();
    }

    [RelayCommand]
    private void Next()
    {
        if (Step == 0)
        {
            if (From is null) { Fail("Choose the account to pay from."); return; }
            if (IsPay && Recipient is null) { Fail("Choose who you are paying."); return; }
            if (IsOwn && To is null) { Fail("Choose the account to move money into."); return; }
            BuildSummary();
            Step = 1;
        }
        else if (Step == 1)
        {
            if (Amount <= 0) { Fail("Enter an amount."); return; }
            if (DayOffset == 0 && From is not null && Amount > _ledger.Spendable(From.Id))
            {
                Fail($"{From.Name} only has {Money.Format(_ledger.Spendable(From.Id))} available.");
                return;
            }
            BuildSummary();
            Step = 2;
        }
    }

    [RelayCommand]
    private void Back()
    {
        ClearError();
        if (Step is 1 or 2) Step--;
    }

    [RelayCommand]
    private void Confirm()
    {
        if (From is null) return;
        var reference = string.IsNullOrWhiteSpace(Reference) ? (IsPay ? "Payment" : "Transfer") : Reference.Trim();
        var date = _ledger.Today.AddDays(DayOffset);
        var target = TargetName;
        string? error;
        if (DayOffset > 0)
            error = _ledger.Schedule(From.Id, IsOwn ? To?.Id : null, IsPay ? Recipient?.Recipient.Id : null, Amount, reference, date);
        else if (IsPay && Recipient is not null)
            error = _ledger.Pay(From.Id, Recipient.Recipient, Amount, reference);
        else if (To is not null)
            error = _ledger.Transfer(From.Id, To.Id, Amount, reference);
        else
            error = "Choose where the money is going.";

        if (error is not null)
        {
            Fail(error);
            return;
        }

        DoneAmount = Amount;
        DoneTitle = DayOffset > 0 ? "Scheduled." : IsPay ? "Sent." : "Moved.";
        DoneDetail = DayOffset > 0
            ? $"To {target} on {Money.Day(date)}. You can cancel it any time before then."
            : IsPay ? $"{target} has it now. Reference: {reference}." : $"It is in {target} now. Reference: {reference}.";
        Step = 3;
        Completed?.Invoke();
    }

    [RelayCommand]
    private void Again()
    {
        SetAmount("0");
        Reference = "";
        DayOffset = 0;
        Recipient = null;
        To = null;
        Search = "";
        ClearError();
        Step = 0;
    }

    [RelayCommand]
    private void ViewActivity() => _main.ShowTransactionsFor(From?.Id);

    [RelayCommand]
    private void CancelScheduled(ScheduledVm item) => _ledger.CancelScheduled(item.Id);

    private void BuildSummary()
    {
        if (From is null) return;
        FromName = From.Name;
        var spendable = _ledger.Spendable(From.Id);
        FromAfter = DayOffset == 0 ? spendable - Amount : spendable;
        AvailableNote = Money.Upper($"{M(spendable, true)} available in {From.Name}");
        if (IsPay && Recipient is not null)
        {
            TargetName = Recipient.Name;
            TargetSub = Recipient.Iban + " · " + Recipient.Bank;
            TargetLogo = Recipient.LogoKey;
        }
        else if (IsOwn && To is not null)
        {
            TargetName = To.Name;
            TargetSub = Money.Upper(To.Account.Tagline);
            TargetLogo = To.LogoKey;
        }
        SummaryWhen = DayOffset == 0 ? "NOW · INSTANT" : Money.Upper(Money.Day(_ledger.Today.AddDays(DayOffset)));
        SummaryReference = string.IsNullOrWhiteSpace(Reference) ? (IsPay ? "Payment" : "Transfer") : Reference.Trim();
    }

    partial void OnReferenceChanged(string value) => BuildSummary();
    partial void OnIsPayChanged(bool value) => BuildSummary();

    private void Fail(string message)
    {
        Error = message;
        HasError = true;
    }

    private void ClearError()
    {
        if (!HasError) return;
        Error = "";
        HasError = false;
    }
}
