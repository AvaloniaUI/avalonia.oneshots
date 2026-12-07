using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeliPos.Models;
using DeliPos.Services;

namespace DeliPos.ViewModels;

public sealed class CashSuggestion
{
    public required decimal Amount { get; init; }
    public required string Caption { get; init; }
    public string Label => Money.F(Amount);
}

public partial class MainViewModel
{
    // ── checkout ───────────────────────────────────────────────────────────────

    public ObservableCollection<Payment> Tenders { get; } = [];
    public ObservableCollection<CashSuggestion> Suggestions { get; } = [];

    [ObservableProperty] public partial bool IsCheckoutOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPayStage), nameof(IsProcessingStage), nameof(IsDoneStage))]
    public partial string Stage { get; set; } = "pay";
    public bool IsPayStage => Stage == "pay";
    public bool IsProcessingStage => Stage == "processing";
    public bool IsDoneStage => Stage == "done";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCard), nameof(IsCash), nameof(IsVoucher), nameof(IsSplit), nameof(ShowKeypad))]
    public partial string Method { get; set; } = "card";
    public bool IsCard => Method == "card";
    public bool IsCash => Method == "cash";
    public bool IsVoucher => Method == "voucher";
    public bool IsSplit => Method == "split";
    public bool ShowKeypad => Method is "cash" or "split";

    [ObservableProperty] public partial decimal AmountDue { get; set; }
    [ObservableProperty] public partial decimal AmountPaid { get; set; }
    [ObservableProperty] public partial decimal Remaining { get; set; }
    /// <summary>What the next tender is aiming for: the balance, or one share of a split.</summary>
    [ObservableProperty] public partial decimal Target { get; set; }
    [ObservableProperty] public partial decimal ChangeDue { get; set; }
    [ObservableProperty] public partial bool HasTenders { get; set; }
    [ObservableProperty] public partial bool HasChangeDue { get; set; }
    [ObservableProperty] public partial string TargetCaption { get; set; } = "To pay";
    [ObservableProperty] public partial string SplitCaption { get; set; } = "Not split";
    [ObservableProperty] public partial string EntryDisplay { get; set; } = "€0.00";
    [ObservableProperty] public partial string VoucherCode { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardIdle), nameof(IsCardReading), nameof(IsCardAuthorising), nameof(IsCardApproved), nameof(IsCardBusy))]
    public partial string CardState { get; set; } = "idle";
    public bool IsCardIdle => CardState == "idle";
    public bool IsCardReading => CardState == "reading";
    public bool IsCardAuthorising => CardState == "authorising";
    public bool IsCardApproved => CardState == "approved";
    public bool IsCardBusy => CardState != "idle";
    [ObservableProperty] public partial string CardStatus { get; set; } = "Present card, phone or watch";

    [ObservableProperty] public partial Receipt? LastReceipt { get; set; }
    [ObservableProperty] public partial string DoneHeadline { get; set; } = "";
    [ObservableProperty] public partial string DoneDetail { get; set; } = "";
    [ObservableProperty] public partial bool DoneHasChange { get; set; }
    [ObservableProperty] public partial string DoneChange { get; set; } = "";

    private string _entry = "";
    private decimal? _customTarget;
    private int _splitWays;
    private int _portionsLeft;
    private decimal _splitShare;
    private bool _displayPay;
    private int _nextReceipt = 4812;

    private decimal EntryAmount =>
        decimal.TryParse(_entry, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 0;

    partial void OnMethodChanged(string value)
    {
        SetEntry("");
        UpdateDue();
    }

    partial void OnCardStateChanged(string value)
    {
        CardStatus = value switch
        {
            "reading" => "Reading card…",
            "authorising" => "Authorising with the bank…",
            "approved" => "Approved",
            _ => "Present card, phone or watch"
        };
        UpdateDisplay();
    }

    partial void OnStageChanged(string value) => UpdateDisplay();
    partial void OnIsCheckoutOpenChanged(bool value) => UpdateDisplay();

    private void BeginPayment()
    {
        ReverseTenders();
        _splitWays = 0;
        _portionsLeft = 0;
        _customTarget = null;
        CardState = "idle";
        VoucherCode = "";
        Stage = "pay";
        Method = "card";
        SetEntry("");
        UpdateDue();
    }

    [RelayCommand]
    private async Task OpenCheckout()
    {
        if (Basket.IsEmpty)
        {
            Toast("Nothing to pay for yet");
            return;
        }
        if (_displayPay) return;
        IsBasketSheetOpen = false;
        BeginPayment();
        IsCheckoutOpen = true;
        if (Basket.Total == 0) await Complete();
    }

    private void ReverseTenders()
    {
        foreach (var t in Tenders)
            if (t.Voucher is not null) t.Voucher.Balance += t.Amount;
        Tenders.Clear();
    }

    [RelayCommand]
    private void CancelCheckout()
    {
        if (IsDoneStage)
        {
            NewSale();
            return;
        }
        if (IsCardBusy || IsProcessingStage) return;
        var had = Tenders.Count > 0;
        ReverseTenders();
        IsCheckoutOpen = false;
        UpdateDue();
        if (had) Toast("Part payments reversed · sale is back on the till");
    }

    [RelayCommand] private void SetMethod(string method) { if (!IsCardBusy) Method = method; }

    private void SetEntry(string value)
    {
        _entry = value;
        EntryDisplay = "€" + (value.Length == 0 ? "0.00" : value);
        ChangeDue = IsCash ? Math.Max(0, EntryAmount - Target) : 0;
        HasChangeDue = ChangeDue > 0;
    }

    private void UpdateDue()
    {
        AmountDue = Basket.Total;
        AmountPaid = Tenders.Sum(t => t.Amount);
        Remaining = Math.Max(0, AmountDue - AmountPaid);
        HasTenders = Tenders.Count > 0;

        if (_customTarget is { } custom) Target = Math.Min(custom, Remaining);
        else if (_splitWays > 0 && _portionsLeft > 1) Target = Math.Min(_splitShare, Remaining);
        else Target = Remaining;

        TargetCaption = _customTarget is not null ? "This part"
            : _splitWays > 0 ? $"Share {_splitWays - _portionsLeft + 1} of {_splitWays}"
            : HasTenders ? "Still to pay" : "To pay";
        SplitCaption = _customTarget is not null ? $"Taking {Money.F(Target)} now, {Money.F(Remaining - Target)} after"
            : _splitWays > 0 ? $"{_splitWays} ways · {Money.F(_splitShare)} each · {_portionsLeft} to go"
            : "Not split — one payment for the balance";

        Suggestions.Clear();
        var t = Target;
        if (t > 0)
        {
            Suggestions.Add(new CashSuggestion { Amount = t, Caption = "Exact" });
            decimal[] steps = [1, 5, 10, 20, 50, 100];
            foreach (var step in steps)
            {
                var up = Math.Ceiling(t / step) * step;
                if (up > t && Suggestions.All(s => s.Amount != up) && Suggestions.Count < 6)
                    Suggestions.Add(new CashSuggestion { Amount = up, Caption = "Change " + Money.F(up - t) });
            }
        }
        SetEntry(_entry);
        UpdateDisplay();
    }

    /// <summary>The on-screen keypad and the physical number keys both come through here.</summary>
    [RelayCommand]
    private void Key(string k)
    {
        if (!IsPayStage || IsCardBusy) return;
        var e = _entry;
        switch (k)
        {
            case "back":
                e = e.Length > 0 ? e[..^1] : "";
                break;
            case "clear":
                e = "";
                break;
            case ".":
                if (!e.Contains('.')) e = (e.Length == 0 ? "0" : e) + ".";
                break;
            default:
                foreach (var ch in k)
                {
                    var dot = e.IndexOf('.');
                    if (dot >= 0 && e.Length - dot > 2) break;
                    if (dot < 0 && e.Length >= 5) break;
                    e = e == "0" ? ch.ToString() : e + ch;
                }
                break;
        }
        SetEntry(e);
    }

    /// <summary>Enter on the keyboard: does the obvious thing for the open method.</summary>
    public void ConfirmEntry()
    {
        if (!IsCheckoutOpen || !IsPayStage) return;
        if (IsCash) AcceptCashCommand.Execute(null);
        else if (IsCard) StartCardCommand.Execute(null);
        else if (IsSplit) CustomPartCommand.Execute(null);
    }

    private async Task AddTender(Payment p)
    {
        Tenders.Add(p);
        _customTarget = null;
        if (_splitWays > 0) _portionsLeft = Math.Max(1, _portionsLeft - 1);
        _entry = "";
        UpdateDue();
        if (Remaining <= 0) await Complete();
        else Toast($"{Money.F(p.Amount)} taken by {p.Method.ToLowerInvariant()} · {Money.F(Remaining)} still to pay");
    }

    [RelayCommand]
    private async Task AcceptCash()
    {
        if (!IsPayStage) return;
        var tendered = EntryAmount;
        if (tendered <= 0)
        {
            Toast("Key in the cash received, or tap a note");
            return;
        }
        var applied = Math.Min(tendered, Target);
        await AddTender(new Payment { Method = "Cash", Amount = applied, Tendered = tendered, Change = tendered - applied });
    }

    [RelayCommand]
    private async Task Suggest(CashSuggestion? s)
    {
        if (s is null || !IsPayStage) return;
        SetEntry(s.Amount.ToString("0.00", CultureInfo.InvariantCulture));
        await AcceptCash();
    }

    [RelayCommand]
    private async Task StartCard()
    {
        if (!IsPayStage || IsCardBusy || Target <= 0) return;
        var amount = Target;
        CardState = "reading";
        await Task.Delay(950);
        CardState = "authorising";
        await Task.Delay(1350);
        CardState = "approved";
        await Task.Delay(800);
        var last4 = (1000 + _rng.Next(9000)).ToString(CultureInfo.InvariantCulture);
        var auth = _rng.Next(0x100000, 0xFFFFFF).ToString("X6", CultureInfo.InvariantCulture);
        CardState = "idle";
        await AddTender(new Payment { Method = "Card", Amount = amount, Reference = $"Contactless •••• {last4} · auth {auth}" });
    }

    [RelayCommand]
    private async Task RedeemVoucher(GiftVoucher? v)
    {
        if (v is null || !IsPayStage) return;
        if (v.IsSpent)
        {
            Toast("That voucher has no balance left");
            return;
        }
        var amount = Math.Min(v.Balance, Target);
        v.Balance -= amount;
        await AddTender(new Payment { Method = "Voucher", Amount = amount, Reference = v.Code, Voucher = v });
    }

    [RelayCommand]
    private async Task RedeemCode()
    {
        var code = VoucherCode.Trim();
        var v = Store.Vouchers.FirstOrDefault(x => x.Code.Equals(code, StringComparison.OrdinalIgnoreCase));
        if (v is null)
        {
            Toast(code.Length == 0 ? "Type a voucher code, or tap a voucher" : "No voucher with that code");
            return;
        }
        VoucherCode = "";
        await RedeemVoucher(v);
    }

    [RelayCommand]
    private void Split(string ways)
    {
        var n = int.Parse(ways, CultureInfo.InvariantCulture);
        _customTarget = null;
        _splitWays = n;
        _portionsLeft = n;
        _splitShare = n == 0 ? 0 : Money.Round(Remaining / n);
        UpdateDue();
    }

    /// <summary>Split by amount: the keyed figure becomes the next part payment.</summary>
    [RelayCommand]
    private void CustomPart()
    {
        var amount = EntryAmount;
        if (amount <= 0 || amount >= Remaining)
        {
            Toast($"Key in a part smaller than {Money.F(Remaining)}");
            return;
        }
        _splitWays = 0;
        _customTarget = amount;
        _entry = "";
        UpdateDue();
    }

    private async Task Complete()
    {
        Stage = "processing";
        await Task.Delay(1000);

        var basket = Basket;
        var receipt = BuildReceipt(basket, Tenders.ToList(), DateTime.Now, Store.Cashier);
        if (basket.Customer is { } c)
        {
            c.Points = c.Points - receipt.PointsRedeemed + receipt.PointsEarned;
            c.History.Insert(0, new PastPurchase { Date = receipt.Time, Summary = receipt.FirstItems, Total = receipt.Total });
        }
        Receipts.Insert(0, receipt);
        LastReceipt = receipt;
        Tenders.Clear();

        DoneHeadline = "Grazie" + (basket.Customer is null ? "" : ", " + basket.Customer.FirstName);
        DoneDetail = $"{receipt.NumberText} · {receipt.TotalText} paid by {receipt.MethodText.ToLowerInvariant()}"
            + (receipt.PointsEarned > 0 ? $" · +{receipt.PointsEarned} pt" : "");
        DoneHasChange = receipt.HasChange;
        DoneChange = receipt.ChangeText;

        Basket = new Basket();
        ApplyHistoryFilter();
        RefreshReports();
        Stage = "done";
    }

    private Receipt BuildReceipt(Basket b, IReadOnlyList<Payment> payments, DateTime time, string cashier)
    {
        b.Recalculate();
        var lines = b.Settle().Select(s => new ReceiptLine
        {
            Product = s.Line.Product,
            Quantity = s.Line.Quantity,
            Gross = s.Line.Gross,
            Discount = s.Discount,
            Total = s.Total
        }).ToList();
        return new Receipt
        {
            Number = _nextReceipt++,
            Time = time,
            Cashier = cashier,
            Terminal = Store.Terminal,
            Lines = lines,
            TaxLines = b.TaxLines.ToList(),
            Payments = payments,
            Subtotal = b.Subtotal,
            DiscountTotal = b.DiscountTotal,
            Total = b.Total,
            Note = b.Note,
            CustomerName = b.Customer?.Name,
            PointsEarned = b.Customer is null ? 0 : b.PointsToEarn,
            PointsRedeemed = b.Rewards.Sum(r => r.Reward.Cost)
        };
    }

    [RelayCommand]
    private void NewSale()
    {
        IsCheckoutOpen = false;
        Stage = "pay";
    }

    [RelayCommand]
    private void ViewLastReceipt()
    {
        var r = LastReceipt;
        NewSale();
        if (r is null) return;
        HistorySearch = "";
        HistoryFilter = "all";
        Go("history");
        SelectReceipt(r);
    }

    // ── loyalty ────────────────────────────────────────────────────────────────

    public ObservableCollection<RewardOffer> RewardOffers { get; } = [];

    [ObservableProperty] public partial bool IsLoyaltyOpen { get; set; }
    [ObservableProperty] public partial string CustomerSearch { get; set; } = "";
    [ObservableProperty] public partial Customer? SelectedCustomer { get; set; }
    [ObservableProperty] public partial bool IsSelectedAttached { get; set; }
    [ObservableProperty] public partial bool NoCustomers { get; set; }
    [ObservableProperty] public partial string PointsAfterText { get; set; } = "";
    [ObservableProperty] public partial string LoyaltyLine { get; set; } = "";

    [RelayCommand]
    private void OpenLoyalty()
    {
        if (Basket.Customer is not null) SelectCustomer(Basket.Customer);
        IsLoyaltyOpen = true;
    }

    [RelayCommand] private void CloseLoyalty() => IsLoyaltyOpen = false;

    partial void OnCustomerSearchChanged(string value)
    {
        var q = value.Trim();
        var any = false;
        foreach (var c in Store.Customers)
        {
            c.IsShown = q.Length == 0
                || c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.CardNo.Replace(" ", "").Contains(q.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)
                || c.Town.Contains(q, StringComparison.OrdinalIgnoreCase)
                || c.Favourite.Contains(q, StringComparison.OrdinalIgnoreCase);
            any |= c.IsShown;
        }
        NoCustomers = !any;
    }

    [RelayCommand]
    private void SelectCustomer(Customer? c)
    {
        if (c is null) return;
        foreach (var x in Store.Customers) x.IsSelected = x == c;
        SelectedCustomer = c;
        RefreshRewards();
    }

    [RelayCommand]
    private void AttachCustomer()
    {
        var c = SelectedCustomer;
        if (c is null) return;
        if (Basket.Customer != c) Basket.Rewards.Clear();
        Basket.Customer = c;
        Recalc();
        Toast($"{c.Name} added · {c.PointsText} pt · {c.Tier}");
    }

    [RelayCommand]
    private void DetachCustomer()
    {
        if (Basket.Customer is null) return;
        Basket.Rewards.Clear();
        Basket.Customer = null;
        Recalc();
        Toast("Customer removed from this sale");
    }

    private decimal CheeseTotal() => Basket.Lines.Where(l => l.Product.Category.Id == "cheese").Sum(l => l.Total);

    private bool Eligible(Reward r, out string why)
    {
        why = "";
        if (Basket.IsEmpty)
        {
            why = "Add items to use rewards";
            return false;
        }
        if (r.Id == "tasting" && CheeseTotal() < r.Value)
        {
            why = $"Needs {Money.F(r.Value)} from the cheese counter";
            return false;
        }
        return true;
    }

    /// <summary>Rebuilds the reward list for the open profile and drops rewards the basket no longer earns.</summary>
    private void RefreshRewards()
    {
        var dropped = false;
        for (var i = Basket.Rewards.Count - 1; i >= 0; i--)
        {
            var a = Basket.Rewards[i];
            var keep = Eligible(a.Reward, out _) && (a.Reward.Kind != RewardKind.AmountOff || a.Amount >= a.Reward.Value);
            if (keep) continue;
            Basket.Rewards.RemoveAt(i);
            Basket.Recalculate();
            dropped = true;
            Toast(a.Reward.Name + " no longer fits this basket · points kept");
        }
        if (dropped) UpdateDisplay();

        var attached = Basket.Customer;
        var spent = Basket.Rewards.Sum(r => r.Reward.Cost);
        LoyaltyLine = attached is null ? ""
            : $"{attached.Tier} · {attached.PointsText} pt" + (Basket.PointsToEarn > 0 ? $" · +{Basket.PointsToEarn} on this sale" : "");

        RewardOffers.Clear();
        var c = SelectedCustomer;
        if (c is null) return;
        var isAttached = attached == c;
        IsSelectedAttached = isAttached;
        var free = c.Points - (isAttached ? spent : 0);
        foreach (var r in Store.Rewards)
        {
            var applied = isAttached ? Basket.Rewards.FirstOrDefault(a => a.Reward == r) : null;
            var can = false;
            string status;
            if (applied is not null) status = "Applied · " + applied.AmountText + " · tap to remove";
            else if (!Eligible(r, out var why)) status = why;
            else if (r.Kind == RewardKind.AmountOff && Basket.Total < r.Value) status = $"Basket is under {Money.F(r.Value)}";
            else if (free < r.Cost) status = $"{r.Cost - free:#,##0} pt short";
            else
            {
                can = true;
                status = "Tap to apply · " + r.ValueText;
            }
            RewardOffers.Add(new RewardOffer { Reward = r, CanApply = can, IsApplied = applied is not null, Status = status });
        }
        var earn = isAttached ? Basket.PointsToEarn : 0;
        PointsAfterText = isAttached
            ? $"After this sale: {c.Points - spent + earn:#,##0} pt" + (spent > 0 ? $"  (−{spent:#,##0} redeemed, +{earn} earned)" : $"  (+{earn} earned)")
            : "Not on this sale yet";
    }

    [RelayCommand]
    private void ToggleReward(RewardOffer? offer)
    {
        var c = SelectedCustomer;
        if (offer is null || c is null) return;
        if (offer.IsApplied)
        {
            var a = Basket.Rewards.First(x => x.Reward == offer.Reward);
            Basket.Rewards.Remove(a);
            Recalc();
            Toast(offer.Reward.Name + " removed · points restored");
            return;
        }
        if (!offer.CanApply)
        {
            Toast(offer.Reward.Name + ": " + offer.Status);
            return;
        }
        if (Basket.Customer != c)
        {
            Basket.Rewards.Clear();
            Basket.Customer = c;
        }
        var applied = new AppliedReward(offer.Reward, c);
        Basket.Rewards.Add(applied);
        Recalc();
        if (Basket.Rewards.Contains(applied))
            Toast($"{offer.Reward.Name} applied · {applied.AmountText} · total now {Money.F(Basket.Total)}");
    }
}
