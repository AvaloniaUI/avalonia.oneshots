using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FauveBank.Models;
using FauveBank.Services;

namespace FauveBank.ViewModels;

public sealed class ReceiptLine
{
    public ReceiptLine(string name, string qty, decimal price)
    {
        Name = name;
        Qty = qty;
        Price = price;
    }

    public string Name { get; }
    public string Qty { get; }
    public decimal Price { get; }
}

public partial class TxnDetailVm : ObservableObject
{
    private static readonly Dictionary<string, string[]> Pools = new()
    {
        ["groceries"] = new[] { "Sourdough loaf", "Oat milk 1 l", "Vine tomatoes", "Mountain cheese", "Eggs, six", "Olive oil 500 ml", "Leeks", "Dark chocolate", "Lemons", "Butter 250 g", "Chickpeas", "Basil, pot" },
        ["dining"] = new[] { "Tagliatelle al ragù", "House red, glass", "Burrata", "Tiramisù", "Espresso", "Shoyu ramen", "Gyoza, five", "Sparkling water", "Flat white", "Cardamom bun", "Falafel plate", "Mint tea" },
        ["transport"] = new[] { "Single journey", "Unlock fee", "Ride, per minute", "Day ticket" },
        ["shopping"] = new[] { "Wool scarf", "Paperback", "Notebook, dotted", "Ceramic cup", "USB-C cable", "Linen shirt", "Desk lamp" },
        ["health"] = new[] { "Prescription charge", "Vitamin D3", "Plasters", "Lip balm", "Consultation" },
        ["entertainment"] = new[] { "Admission, adult", "Cloakroom", "Programme", "Drinks" },
    };

    private readonly Ledger _ledger;
    private bool _loading = true;

    public TxnDetailVm(Txn txn, Ledger ledger)
    {
        _ledger = ledger;
        Txn = txn;
        var merchant = ledger.Merchant(txn.MerchantId);
        var cat = Categories.Get(txn.CategoryId);
        Title = txn.Title;
        LogoKey = txn.MerchantId;
        Amount = txn.Amount;
        Blurb = merchant?.Blurb ?? (txn.MerchantId.StartsWith("rcp:", StringComparison.Ordinal) ? "Saved recipient" : "Between your accounts");
        Place = string.IsNullOrEmpty(txn.Location) ? "—" : merchant is { Country: not "DE" } ? $"{txn.Location}, {merchant.Country}" : txn.Location;
        DateLong = Money.Upper(txn.When.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture)) + " · " + Money.Time(txn.When);
        Method = txn.Method;
        AccountName = ledger.Account(txn.AccountId).Name + " ·· " + ledger.Account(txn.AccountId).Last4;
        Reference = string.IsNullOrEmpty(txn.Reference) ? "—" : txn.Reference;
        Fx = txn.Fx ?? "";
        HasFx = !string.IsNullOrEmpty(txn.Fx);
        Status = txn.When.Date == ledger.Today ? "PENDING · SETTLES TOMORROW" : "COMPLETED";
        TxnId = Money.Upper(txn.Id);
        CanRecategorise = cat.IsSpend;
        Note = txn.Note ?? "";
        CategoryChoices = Categories.Spending().Select(c => new ChipVm(c.Id, Money.Upper(c.Name), c.Id == txn.CategoryId, OnCategory, c.Color)).ToList();
        CategoryName = Money.Upper(cat.Name);
        BuildReceipt(txn, merchant);
        _loading = false;
    }

    public Txn Txn { get; }
    public string Title { get; }
    public string LogoKey { get; }
    public decimal Amount { get; }
    public string Blurb { get; }
    public string Place { get; }
    public string DateLong { get; }
    public string Method { get; }
    public string AccountName { get; }
    public string Reference { get; }
    public string Fx { get; }
    public bool HasFx { get; }
    public string Status { get; }
    public string TxnId { get; }
    public bool CanRecategorise { get; }
    public List<ChipVm> CategoryChoices { get; }
    public List<ReceiptLine> Receipt { get; } = new();
    public bool HasReceipt { get; private set; }
    public string ReceiptNo { get; private set; } = "";
    public string VatLabel { get; private set; } = "";
    public decimal Vat { get; private set; }
    public decimal Net { get; private set; }
    public decimal Total { get; private set; }

    [ObservableProperty] public partial string CategoryName { get; set; } = "";
    [ObservableProperty] public partial string Note { get; set; } = "";

    partial void OnNoteChanged(string value)
    {
        if (!_loading) _ledger.SetNote(Txn, value);
    }

    private void OnCategory(ChipVm chip)
    {
        if (_loading) return;
        if (!chip.IsOn)
        {
            if (CategoryChoices.All(c => !c.IsOn)) chip.IsOn = true;
            return;
        }
        _loading = true;
        foreach (var c in CategoryChoices)
            if (c != chip) c.IsOn = false;
        _loading = false;
        CategoryName = chip.Label;
        _ledger.SetCategory(Txn, chip.Id);
    }

    private void BuildReceipt(Txn txn, Merchant? merchant)
    {
        if (txn.Amount >= 0 || merchant is null) return;
        HasReceipt = true;
        var total = -txn.Amount;
        var seed = 17;
        foreach (var ch in txn.Id) seed = unchecked(seed * 31 + ch);
        var rng = new Rng(seed);
        ReceiptNo = $"{merchant.Id[..Math.Min(3, merchant.Id.Length)].ToUpperInvariant()}-{txn.When:yyMMdd}-{1000 + rng.Int(8999)}";

        if (Pools.TryGetValue(merchant.CategoryId, out var pool) && total < 400)
        {
            var count = merchant.CategoryId == "groceries" ? 2 + rng.Int(5) : 1 + rng.Int(3);
            if (total < 8) count = 1;
            var weights = new double[count];
            double sum = 0;
            for (var i = 0; i < count; i++)
            {
                weights[i] = 0.4 + rng.Next();
                sum += weights[i];
            }
            var used = new HashSet<string>();
            decimal run = 0;
            for (var i = 0; i < count; i++)
            {
                var name = rng.Pick(pool);
                var guard = 0;
                while (!used.Add(name) && guard++ < 8) name = rng.Pick(pool);
                var price = i == count - 1 ? total - run : Math.Round(total * (decimal)(weights[i] / sum), 2);
                run += price;
                Receipt.Add(new ReceiptLine(name, "1 ×", price));
            }
        }
        else
        {
            Receipt.Add(new ReceiptLine(string.IsNullOrEmpty(txn.Reference) ? merchant.Blurb : txn.Reference, "1 ×", total));
        }

        var rate = merchant.CategoryId == "groceries" ? 0.07m : merchant.Country == "DE" ? 0.19m : 0.10m;
        Total = total;
        Net = Math.Round(total / (1 + rate), 2);
        Vat = total - Net;
        VatLabel = $"VAT {rate * 100:0}% INCLUDED";
    }
}

public partial class TransactionsViewModel : ViewModelBase
{
    public const double AmountCap = 1500;
    private readonly Ledger _ledger;
    private bool _suspend;

    public TransactionsViewModel(Ledger ledger)
    {
        _ledger = ledger;
        CategoryChips = Categories.All.Select(c => new ChipVm(c.Id, Money.Upper(c.Name), false, _ => Apply(), c.Color)).ToList();
        AccountChips = ledger.Accounts.Select(a => new ChipVm(a.Id, Money.Upper(a.Name), false, _ => Apply(), a.Accent)).ToList();
        DirectionChips = new List<ChipVm>
        {
            new("out", "MONEY OUT", false, OnDirection),
            new("in", "MONEY IN", false, OnDirection),
        };
        ledger.Changed += Apply;
        Apply();
    }

    public List<ChipVm> CategoryChips { get; }
    public List<ChipVm> AccountChips { get; }
    public List<ChipVm> DirectionChips { get; }

    [ObservableProperty] public partial string Search { get; set; } = "";
    [ObservableProperty] public partial double MinAmount { get; set; }
    [ObservableProperty] public partial double MaxAmount { get; set; } = AmountCap;
    [ObservableProperty] public partial string AmountLabel { get; set; } = "ANY AMOUNT";
    [ObservableProperty] public partial List<object> Rows { get; set; } = new();
    [ObservableProperty] public partial string Summary { get; set; } = "";
    [ObservableProperty] public partial decimal TotalOut { get; set; }
    [ObservableProperty] public partial decimal TotalIn { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial bool FiltersOpen { get; set; }
    [ObservableProperty] public partial string FilterLabel { get; set; } = "FILTERS";
    [ObservableProperty] public partial object? SelectedRow { get; set; }
    [ObservableProperty] public partial TxnDetailVm? Detail { get; set; }
    [ObservableProperty] public partial bool IsDetailOpen { get; set; }

    partial void OnSearchChanged(string value) => Apply();

    partial void OnMinAmountChanged(double value)
    {
        if (value > MaxAmount) MaxAmount = value;
        Apply();
    }

    partial void OnMaxAmountChanged(double value)
    {
        if (value < MinAmount) MinAmount = value;
        Apply();
    }

    partial void OnSelectedRowChanged(object? value)
    {
        if (value is not TxnRowVm row) return;
        Detail = new TxnDetailVm(row.Txn, _ledger);
        IsDetailOpen = true;
    }

    private void OnDirection(ChipVm chip)
    {
        if (chip.IsOn)
            foreach (var c in DirectionChips)
                if (c != chip && c.IsOn) c.IsOn = false;
        Apply();
    }

    [RelayCommand]
    private void CloseDetail()
    {
        IsDetailOpen = false;
        SelectedRow = null;
    }

    [RelayCommand]
    private void ToggleFilters() => FiltersOpen = !FiltersOpen;

    [RelayCommand]
    private void Reset()
    {
        _suspend = true;
        Search = "";
        MinAmount = 0;
        MaxAmount = AmountCap;
        foreach (var c in CategoryChips) c.IsOn = false;
        foreach (var c in AccountChips) c.IsOn = false;
        foreach (var c in DirectionChips) c.IsOn = false;
        _suspend = false;
        Apply();
    }

    public void FocusAccount(string? accountId)
    {
        _suspend = true;
        foreach (var c in AccountChips) c.IsOn = c.Id == accountId;
        _suspend = false;
        FiltersOpen = accountId is not null;
        Apply();
    }

    private void Apply()
    {
        if (_suspend) return;
        var cats = CategoryChips.Where(c => c.IsOn).Select(c => c.Id).ToHashSet();
        var accts = AccountChips.Where(c => c.IsOn).Select(c => c.Id).ToHashSet();
        var dir = DirectionChips.FirstOrDefault(c => c.IsOn)?.Id;
        var q = Search.Trim();
        var min = (decimal)MinAmount;
        var max = MaxAmount >= AmountCap ? decimal.MaxValue : (decimal)MaxAmount;

        AmountLabel = MinAmount <= 0 && MaxAmount >= AmountCap ? "ANY AMOUNT"
            : MaxAmount >= AmountCap ? $"€{MinAmount:0} AND ABOVE"
            : $"€{MinAmount:0} – €{MaxAmount:0}";
        var active = cats.Count + accts.Count + (dir is null ? 0 : 1) + (AmountLabel == "ANY AMOUNT" ? 0 : 1);
        FilterLabel = active == 0 ? "FILTERS" : $"FILTERS · {active}";

        var rows = new List<object>();
        var day = new List<TxnRowVm>();
        DateTime? current = null;
        decimal net = 0, outSum = 0, inSum = 0;
        var count = 0;

        void Flush()
        {
            if (current is null || day.Count == 0) return;
            rows.Add(new DateHeaderVm(current.Value, net, day.Count, _ledger.Today));
            rows.AddRange(day);
            day.Clear();
            net = 0;
        }

        foreach (var t in _ledger.Txns)
        {
            if (cats.Count > 0 && !cats.Contains(t.CategoryId)) continue;
            if (accts.Count > 0 && !accts.Contains(t.AccountId)) continue;
            if (dir == "out" && t.Amount >= 0) continue;
            if (dir == "in" && t.Amount <= 0) continue;
            var abs = Math.Abs(t.Amount);
            if (abs < min || abs > max) continue;
            if (q.Length > 0 && !Matches(t, q)) continue;

            if (current != t.When.Date)
            {
                Flush();
                current = t.When.Date;
            }
            day.Add(new TxnRowVm(t, _ledger));
            net += t.Amount;
            if (t.Amount < 0) outSum -= t.Amount; else inSum += t.Amount;
            count++;
        }
        Flush();

        Rows = rows;
        TotalOut = outSum;
        TotalIn = inSum;
        IsEmpty = count == 0;
        Summary = count == 1 ? "1 TRANSACTION" : $"{count.ToString("#,##0", CultureInfo.InvariantCulture)} TRANSACTIONS";
    }

    private bool Matches(Txn t, string q)
    {
        const StringComparison c = StringComparison.OrdinalIgnoreCase;
        return t.Title.Contains(q, c)
               || t.Location.Contains(q, c)
               || t.Method.Contains(q, c)
               || Categories.Get(t.CategoryId).Name.Contains(q, c)
               || (t.Reference?.Contains(q, c) ?? false)
               || (t.Note?.Contains(q, c) ?? false)
               || Math.Abs(t.Amount).ToString("0.00", CultureInfo.InvariantCulture).Contains(q, c);
    }
}
