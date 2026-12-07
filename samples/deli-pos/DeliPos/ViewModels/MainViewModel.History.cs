using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeliPos.Models;
using DeliPos.Services;

namespace DeliPos.ViewModels;

public partial class MainViewModel
{
    // ── transaction history ────────────────────────────────────────────────────

    public ObservableCollection<Receipt> Receipts { get; } = [];
    public ObservableCollection<Receipt> FilteredReceipts { get; } = [];

    [ObservableProperty] public partial string HistorySearch { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFilterAll), nameof(IsFilterCard), nameof(IsFilterCash), nameof(IsFilterVoucher), nameof(IsFilterRefunded))]
    public partial string HistoryFilter { get; set; } = "all";
    public bool IsFilterAll => HistoryFilter == "all";
    public bool IsFilterCard => HistoryFilter == "card";
    public bool IsFilterCash => HistoryFilter == "cash";
    public bool IsFilterVoucher => HistoryFilter == "voucher";
    public bool IsFilterRefunded => HistoryFilter == "refunded";

    [ObservableProperty] public partial string HistorySummary { get; set; } = "";
    [ObservableProperty] public partial bool NoReceipts { get; set; }
    [ObservableProperty] public partial Receipt? SelectedReceipt { get; set; }
    [ObservableProperty] public partial bool HasSelectedReceipt { get; set; }
    /// <summary>Narrow layouts show one pane at a time; this flips from the list to the receipt.</summary>
    [ObservableProperty] public partial bool IsReceiptDetailOpen { get; set; }
    [ObservableProperty] public partial bool HasMarked { get; set; }
    [ObservableProperty] public partial string RefundSelectionText { get; set; } = "Tap lines to refund them";

    partial void OnHistorySearchChanged(string value) => ApplyHistoryFilter();
    partial void OnHistoryFilterChanged(string value) => ApplyHistoryFilter();

    [RelayCommand] private void SetHistoryFilter(string f) => HistoryFilter = f;

    private void ApplyHistoryFilter()
    {
        var q = HistorySearch.Trim();
        FilteredReceipts.Clear();
        decimal total = 0;
        foreach (var r in Receipts)
        {
            var ok = HistoryFilter switch
            {
                "card" => r.Payments.Any(p => p.Method == "Card"),
                "cash" => r.Payments.Any(p => p.Method == "Cash"),
                "voucher" => r.Payments.Any(p => p.Method == "Voucher"),
                "refunded" => r.IsRefunded,
                _ => true
            };
            if (ok && q.Length > 0)
                ok = r.Number.ToString(CultureInfo.InvariantCulture).Contains(q, StringComparison.Ordinal)
                     || r.Cashier.Contains(q, StringComparison.OrdinalIgnoreCase)
                     || r.MethodText.Contains(q, StringComparison.OrdinalIgnoreCase)
                     || (r.CustomerName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false)
                     || r.TotalText.Contains(q, StringComparison.Ordinal)
                     || r.Lines.Any(l => l.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
            if (!ok) continue;
            FilteredReceipts.Add(r);
            total += r.Total - r.RefundedTotal;
        }
        NoReceipts = FilteredReceipts.Count == 0;
        HistorySummary = $"{FilteredReceipts.Count} {(FilteredReceipts.Count == 1 ? "receipt" : "receipts")} · {Money.F(total)} net";
        if (SelectedReceipt is null || !FilteredReceipts.Contains(SelectedReceipt))
            SetSelectedReceipt(FilteredReceipts.FirstOrDefault());
    }

    private void SetSelectedReceipt(Receipt? r)
    {
        if (SelectedReceipt is { } old)
        {
            old.IsSelected = false;
            foreach (var l in old.Lines) l.IsMarked = false;
        }
        SelectedReceipt = r;
        HasSelectedReceipt = r is not null;
        if (r is not null) r.IsSelected = true;
        UpdateMarked();
    }

    [RelayCommand]
    private void SelectReceipt(Receipt? r)
    {
        if (r is null) return;
        SetSelectedReceipt(r);
        IsReceiptDetailOpen = true;
    }

    [RelayCommand] private void CloseReceiptDetail() => IsReceiptDetailOpen = false;

    [RelayCommand]
    private void ToggleMark(ReceiptLine? line)
    {
        if (line is null || line.IsRefunded) return;
        line.IsMarked = !line.IsMarked;
        UpdateMarked();
    }

    private void UpdateMarked()
    {
        var marked = SelectedReceipt?.Lines.Where(l => l.IsMarked).ToList() ?? [];
        HasMarked = marked.Count > 0;
        RefundSelectionText = marked.Count == 0 ? "Tap lines to refund them"
            : $"Refund {marked.Count} {(marked.Count == 1 ? "line" : "lines")} · {Money.F(marked.Sum(l => l.Total))}";
    }

    private void RefundLines(Receipt r, List<ReceiptLine> lines, bool restock, DateTime time)
    {
        if (lines.Count == 0) return;
        var amount = lines.Sum(l => l.Total);
        foreach (var l in lines)
        {
            l.IsRefunded = true;
            l.IsMarked = false;
            if (restock) l.Product.Stock += l.Quantity;
        }
        r.Refunds.Add(new Refund { Time = time, Amount = amount, Method = r.PrimaryMethod, Cashier = Store.Cashier });
        r.RefundedTotal += amount;
        if (restock && r.CustomerName is not null && Store.Customers.FirstOrDefault(c => c.Name == r.CustomerName) is { } c)
            c.Points = Math.Max(0, c.Points - (int)Math.Floor(amount));
    }

    [RelayCommand]
    private void RefundMarked()
    {
        var r = SelectedReceipt;
        if (r is null) return;
        var lines = r.Lines.Where(l => l.IsMarked && !l.IsRefunded).ToList();
        if (lines.Count == 0)
        {
            Toast("Tap the lines to refund first");
            return;
        }
        var amount = lines.Sum(l => l.Total);
        RefundLines(r, lines, true, DateTime.Now);
        AfterRefund(r, amount);
    }

    [RelayCommand]
    private void RefundAll()
    {
        var r = SelectedReceipt;
        if (r is null) return;
        var lines = r.Lines.Where(l => !l.IsRefunded).ToList();
        if (lines.Count == 0)
        {
            Toast("This receipt is already fully refunded");
            return;
        }
        var amount = lines.Sum(l => l.Total);
        RefundLines(r, lines, true, DateTime.Now);
        AfterRefund(r, amount);
    }

    private void AfterRefund(Receipt r, decimal amount)
    {
        UpdateMarked();
        RefreshReports();
        ApplyHistoryFilter();
        Toast($"{Money.F(amount)} refunded to {r.PrimaryMethod.ToLowerInvariant()} · stock returned");
    }

    // ── printer overlay: reprints and the Z report ─────────────────────────────

    public ObservableCollection<ReportRow> ZRows { get; } = [];

    [ObservableProperty] public partial bool IsPrinterOpen { get; set; }
    [ObservableProperty] public partial bool IsPrintingZ { get; set; }
    [ObservableProperty] public partial bool IsPrintingReceipt { get; set; }
    [ObservableProperty] public partial Receipt? PrinterReceipt { get; set; }
    [ObservableProperty] public partial string PrinterTitle { get; set; } = "";

    [RelayCommand]
    private void Reprint()
    {
        if (SelectedReceipt is null) return;
        PrinterReceipt = SelectedReceipt;
        PrinterTitle = "Reprinting " + SelectedReceipt.NumberText;
        IsPrintingZ = false;
        IsPrintingReceipt = true;
        IsPrinterOpen = true;
    }

    [RelayCommand] private void ClosePrinter() => IsPrinterOpen = false;

    [RelayCommand]
    private void PrintZ()
    {
        RefreshReports();
        ZRows.Clear();
        void Row(string label, string value, string detail = "") => ZRows.Add(new ReportRow { Label = label, Value = value, Detail = detail });
        Row("Gross sales", Money.F(_gross));
        Row("Refunds", Money.F(-_refunds));
        Row("Net sales", Money.F(_gross - _refunds), "rule");
        foreach (var p in PaymentRows) Row(p.Label, p.Value);
        Row("VAT included", Money.F(_vat), "rule");
        Row("Opening float", Money.F(OpeningFloat));
        Row("Cash expected", Money.F(ExpectedCash));
        Row("Cash counted", Money.F(CountedCash));
        Row("Variance", Money.F(Variance), "rule");
        PrinterTitle = "Z report · " + DateTime.Now.ToString("d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
        IsPrintingReceipt = false;
        IsPrintingZ = true;
        IsPrinterOpen = true;
    }

    // ── end-of-day report ──────────────────────────────────────────────────────

    public ObservableCollection<Kpi> Kpis { get; } = [];
    public ObservableCollection<ReportRow> CategoryRows { get; } = [];
    public ObservableCollection<ReportRow> Bestsellers { get; } = [];
    public ObservableCollection<ReportRow> PaymentRows { get; } = [];
    public ObservableCollection<ReportRow> VatRows { get; } = [];
    public ObservableCollection<DenomCount> Denoms { get; } = [];

    [ObservableProperty] public partial List<ChartPoint> HourlySales { get; set; } = [];
    [ObservableProperty] public partial List<ChartPoint> CategorySales { get; set; } = [];
    [ObservableProperty] public partial string ReportPeriod { get; set; } = "";

    public decimal OpeningFloat => 150m;
    [ObservableProperty] public partial decimal CashTaken { get; set; }
    [ObservableProperty] public partial decimal CashRefunded { get; set; }
    [ObservableProperty] public partial decimal ExpectedCash { get; set; }
    [ObservableProperty] public partial decimal CountedCash { get; set; }
    [ObservableProperty] public partial decimal Variance { get; set; }
    [ObservableProperty] public partial string VarianceText { get; set; } = "";
    [ObservableProperty] public partial bool IsBalanced { get; set; }
    [ObservableProperty] public partial bool IsShort { get; set; }
    [ObservableProperty] public partial bool IsOver { get; set; }

    private decimal _gross, _refunds, _vat;

    private static string Share(decimal part, decimal whole) =>
        whole <= 0 ? "0%" : (part / whole * 100m).ToString("0", CultureInfo.InvariantCulture) + "%";

    private void RefreshReports()
    {
        var all = Receipts.ToList();
        _gross = all.Sum(r => r.Total);
        _refunds = all.Sum(r => r.RefundedTotal);
        var net = _gross - _refunds;
        var sold = all.SelectMany(r => r.Lines).Where(l => !l.IsRefunded).ToList();
        var pieces = sold.Sum(l => l.Product.ByWeight ? 1 : (int)l.Quantity);

        Kpis.Clear();
        Kpis.Add(new Kpi { Label = "Net sales", Value = Money.F(net), Detail = $"{Money.F(_gross)} gross, {Money.F(_refunds)} refunded" });
        Kpis.Add(new Kpi { Label = "Transactions", Value = all.Count.ToString(CultureInfo.InvariantCulture), Detail = all.Count(r => r.IsRefunded) + " with a refund" });
        Kpis.Add(new Kpi { Label = "Average basket", Value = Money.F(all.Count == 0 ? 0 : Money.Round(_gross / all.Count)), Detail = "gross, per receipt" });
        Kpis.Add(new Kpi { Label = "Items sold", Value = pieces.ToString("#,##0", CultureInfo.InvariantCulture), Detail = sold.Where(l => l.Product.ByWeight).Sum(l => l.Quantity).ToString("0.0", CultureInfo.InvariantCulture) + " kg over the scale" });

        // Sales by hour (gross, at the time of sale), one bar for every hour the till was open.
        var hourly = new List<ChartPoint>();
        if (all.Count > 0)
        {
            var first = all.Min(r => r.Time);
            var start = new DateTime(first.Year, first.Month, first.Day, first.Hour, 0, 0);
            var now = DateTime.Now;
            for (var h = start; h <= now; h = h.AddHours(1))
            {
                var end = h.AddHours(1);
                hourly.Add(new ChartPoint(h.ToString("HH", CultureInfo.InvariantCulture), (double)all.Where(r => r.Time >= h && r.Time < end).Sum(r => r.Total)));
            }
            ReportPeriod = $"{first:HH:mm} – {now:HH:mm} · {Store.Terminal}";
        }
        HourlySales = hourly;

        // Net sales by category: the same seven slices every time, so the palette lines up.
        CategoryRows.Clear();
        var cats = new List<ChartPoint>();
        foreach (var c in Store.Categories)
        {
            var value = sold.Where(l => l.Product.Category == c).Sum(l => l.Total);
            cats.Add(new ChartPoint(c.Name, (double)value));
            CategoryRows.Add(new ReportRow
            {
                Label = c.Name, Detail = c.Italian, Value = Money.F(value), Share = Share(value, net),
                Fraction = net <= 0 ? 0 : (double)(value / net), Brush = c.AccentBrush
            });
        }
        CategorySales = cats;

        Bestsellers.Clear();
        var rank = 0;
        var top = sold.GroupBy(l => l.Product)
            .Select(g => (Product: g.Key, Revenue: g.Sum(l => l.Total), Qty: g.Sum(l => l.Quantity)))
            .OrderByDescending(x => x.Revenue).Take(8).ToList();
        var best = top.Count == 0 ? 1 : top[0].Revenue;
        foreach (var x in top)
            Bestsellers.Add(new ReportRow
            {
                Rank = (++rank).ToString("00", CultureInfo.InvariantCulture),
                Label = x.Product.Name,
                Detail = x.Product.ByWeight ? x.Qty.ToString("0.000", CultureInfo.InvariantCulture) + " kg" : x.Qty.ToString("0", CultureInfo.InvariantCulture) + " sold",
                Value = Money.F(x.Revenue),
                Fraction = best <= 0 ? 0 : (double)(x.Revenue / best),
                Brush = x.Product.AccentBrush,
                Product = x.Product
            });

        PaymentRows.Clear();
        IBrush[] tones = [new ImmutableSolidColorBrush(Color.Parse("#2F3A1F")), new ImmutableSolidColorBrush(Color.Parse("#B5532F")), new ImmutableSolidColorBrush(Color.Parse("#C9A227"))];
        var m = 0;
        foreach (var method in new[] { "Card", "Cash", "Voucher" })
        {
            var taken = all.SelectMany(r => r.Payments).Where(p => p.Method == method).Sum(p => p.Amount);
            var back = all.SelectMany(r => r.Refunds).Where(f => f.Method == method).Sum(f => f.Amount);
            var count = all.SelectMany(r => r.Payments).Count(p => p.Method == method);
            PaymentRows.Add(new ReportRow
            {
                Label = method, Detail = count + (count == 1 ? " payment" : " payments") + (back > 0 ? $" · {Money.F(back)} refunded" : ""),
                Value = Money.F(taken - back), Share = Share(taken - back, net),
                Fraction = net <= 0 ? 0 : Math.Max(0, (double)((taken - back) / net)), Brush = tones[m++]
            });
            if (method == "Cash")
            {
                CashTaken = taken;
                CashRefunded = back;
            }
        }

        VatRows.Clear();
        _vat = 0;
        foreach (var g in sold.GroupBy(l => l.Product.TaxRate).OrderBy(g => g.Key))
        {
            var t = new TaxLine { Rate = g.Key, Gross = g.Sum(l => l.Total) };
            _vat += t.Tax;
            VatRows.Add(new ReportRow { Label = t.RateText, Detail = "net " + Money.F(t.Net), Value = Money.F(t.Tax), Share = Money.F(t.Gross) });
        }

        ExpectedCash = OpeningFloat + CashTaken - CashRefunded;
        UpdateCashCount();
    }

    private void UpdateCashCount()
    {
        CountedCash = Denoms.Sum(d => d.Total);
        Variance = CountedCash - ExpectedCash;
        IsBalanced = Variance == 0;
        IsShort = Variance < 0;
        IsOver = Variance > 0;
        VarianceText = IsBalanced ? "The drawer balances" : IsShort ? $"{Money.F(-Variance)} short" : $"{Money.F(Variance)} over";
    }

    /// <summary>Fills the drawer count so it starts the evening fifty cents short of what the till expects.</summary>
    private void SeedCashCount()
    {
        (decimal Value, int Cap)[] plan =
        [
            (50m, 3), (20m, 7), (10m, 9), (5m, 9), (2m, 12), (1m, 14), (0.50m, 9), (0.20m, 9), (0.10m, 9), (0.05m, 7), (0.02m, 6), (0.01m, 6)
        ];
        var left = Math.Max(0, ExpectedCash - 0.50m);
        var counts = new int[plan.Length];
        for (var pass = 0; pass < 2; pass++)
            for (var i = 0; i < plan.Length; i++)
            {
                var n = (int)Math.Floor(left / plan[i].Value);
                if (pass == 0) n = Math.Min(n, plan[i].Cap);
                counts[i] += n;
                left -= n * plan[i].Value;
            }
        Denoms.Clear();
        for (var i = 0; i < plan.Length; i++) Denoms.Add(new DenomCount { Value = plan[i].Value, Count = counts[i] });
        UpdateCashCount();
    }

    [RelayCommand]
    private void IncDenom(DenomCount? d)
    {
        if (d is null) return;
        d.Count++;
        UpdateCashCount();
    }

    [RelayCommand]
    private void DecDenom(DenomCount? d)
    {
        if (d is null || d.Count == 0) return;
        d.Count--;
        UpdateCashCount();
    }

    // ── customer-facing display ────────────────────────────────────────────────

    public List<Promo> Promos { get; }
    [ObservableProperty] public partial Promo CurrentPromo { get; set; } = null!;
    [ObservableProperty] public partial string DisplayHeadline { get; set; } = "";
    [ObservableProperty] public partial string DisplayDetail { get; set; } = "";
    [ObservableProperty] public partial string DisplayPrice { get; set; } = "";
    [ObservableProperty] public partial string DisplayInstruction { get; set; } = "";
    [ObservableProperty] public partial string DisplayStep { get; set; } = "";
    [ObservableProperty] public partial bool DisplayPaying { get; set; }
    [ObservableProperty] public partial bool DisplayThanks { get; set; }
    [ObservableProperty] public partial Product? DisplayProduct { get; set; }

    /// <summary>Keeps the customer display in step with the till: called after anything that changes the sale or its payment.</summary>
    private void UpdateDisplay()
    {
        var line = LastLine;
        if (Basket.IsEmpty || line is null)
        {
            DisplayProduct = null;
            DisplayHeadline = "Benvenuti";
            DisplayDetail = "Welcome to " + Store.Brand;
            DisplayPrice = "";
        }
        else
        {
            DisplayProduct = line.Product;
            DisplayHeadline = line.Product.Name;
            DisplayDetail = line.QtyText + " " + line.DetailText;
            DisplayPrice = line.TotalText;
        }

        if ((DisplayThanks || IsDoneStage && IsCheckoutOpen) && Basket.IsEmpty && LastReceipt is { } paid)
        {
            DisplayHeadline = "Grazie";
            DisplayDetail = $"{paid.NumberText} · {paid.TotalText} paid by {paid.MethodText.ToLowerInvariant()}";
        }

        var paying = (IsCheckoutOpen || _displayPay) && !Basket.IsEmpty && IsPayStage;
        DisplayPaying = paying;
        if (DisplayThanks || IsDoneStage && IsCheckoutOpen)
        {
            DisplayStep = "Paid";
            DisplayInstruction = "Grazie! Your receipt is printing.";
        }
        else if (IsProcessingStage && (IsCheckoutOpen || _displayPay))
        {
            DisplayStep = "Payment";
            DisplayInstruction = "One moment — finishing your payment.";
        }
        else if (paying)
        {
            DisplayStep = HasTenders ? $"{Money.F(AmountPaid)} paid · {Money.F(Remaining)} to go" : "Payment";
            DisplayInstruction = Method switch
            {
                "cash" => HasChangeDue ? $"Cash received. Your change is {Money.F(ChangeDue)}." : "Paying in cash — please hand it to the cashier.",
                "voucher" => "Gift voucher — please show the code to the cashier.",
                "split" => "Splitting the bill — the cashier will take each part in turn.",
                _ => CardState switch
                {
                    "reading" => "Reading your card — hold it still.",
                    "authorising" => "Authorising — please wait.",
                    "approved" => "Approved. Thank you.",
                    _ => "Hold your card, phone or watch near the reader."
                }
            };
        }
        else if (Basket.IsEmpty)
        {
            DisplayStep = "Open";
            DisplayInstruction = "We'll be right with you.";
        }
        else
        {
            DisplayStep = Basket.ItemCountText;
            DisplayInstruction = "Please check your items as they are added.";
        }
    }

    /// <summary>Operator strip on the customer display: simulate a scan without leaving the screen.</summary>
    [RelayCommand]
    private void DisplayScan()
    {
        if (_displayPay) return;
        var p = RandomInStock();
        var qty = p.ByWeight ? Math.Min(p.Stock, Math.Round((decimal)(0.12 + _rng.NextDouble() * 0.4), 3)) : 1m;
        AddToBasket(p, qty, announce: false);
    }

    /// <summary>Operator strip on the customer display: run a contactless payment the customer can follow.</summary>
    [RelayCommand]
    private async Task DisplayPay()
    {
        if (_displayPay) return;
        if (Basket.IsEmpty)
        {
            Toast("Scan something first");
            return;
        }
        BeginPayment();
        _displayPay = true;
        UpdateDisplay();
        await Task.Delay(1600);
        await StartCard();
        _displayPay = false;
        DisplayThanks = true;
        UpdateDisplay();
        await Task.Delay(4200);
        DisplayThanks = false;
        if (!IsCheckoutOpen) Stage = "pay";
        UpdateDisplay();
    }

    // ── the day so far ─────────────────────────────────────────────────────────

    private Product WeightedProduct(List<Product> pool, int totalWeight)
    {
        var roll = _rng.Next(totalWeight);
        foreach (var p in pool)
        {
            roll -= p.Popularity + 12;
            if (roll < 0) return p;
        }
        return pool[^1];
    }

    /// <summary>
    /// Builds the trading day up to now by ringing real baskets through the same engine the till uses,
    /// so history and reports have something true to show whenever the app is opened.
    /// </summary>
    private void SeedDay()
    {
        var now = DateTime.Now;
        var open = now.AddHours(-9);
        var pool = Store.Products.Where(p => !p.IsOut).ToList();
        var weight = pool.Sum(p => p.Popularity + 12);

        var times = new List<DateTime>();
        while (times.Count < 58)
        {
            var t = open.AddMinutes(_rng.NextDouble() * (9 * 60 - 3));
            var h = t.Hour + t.Minute / 60.0;
            var busy = 0.35 + 0.65 * Math.Exp(-Math.Pow(h - 12.4, 2) / 2.2) + 0.5 * Math.Exp(-Math.Pow(h - 18.2, 2) / 1.6)
                       + 0.3 * Math.Exp(-Math.Pow(h - 8.3, 2) / 1.2);
            if (_rng.NextDouble() < busy) times.Add(t);
        }
        times.Sort();

        var handover = open.AddHours(4.5);
        var built = new List<Receipt>();
        foreach (var time in times)
        {
            var b = new Basket();
            var count = 1 + _rng.Next(5) + (_rng.Next(6) == 0 ? 3 : 0);
            for (var i = 0; i < count; i++)
            {
                var p = WeightedProduct(pool, weight);
                if (p.ByWeight) b.Lines.Add(new BasketLine(p, Math.Round((decimal)(0.1 + _rng.NextDouble() * 0.45), 3)));
                else if (b.Lines.FirstOrDefault(l => l.Product == p) is { } existing) existing.Quantity++;
                else b.Lines.Add(new BasketLine(p, 1 + (_rng.Next(5) == 0 ? 1 : 0)));
            }
            if (_rng.Next(9) == 0) b.Lines[0].DiscountPct = 0.10m;
            if (_rng.Next(12) == 0) b.DiscountPct = 0.05m;
            if (_rng.Next(3) == 0) b.Customer = Store.Customers[_rng.Next(Store.Customers.Count)];
            if (_rng.Next(14) == 0) b.Note = "Gift wrap";
            b.Recalculate();

            var total = b.Total;
            var payments = new List<Payment>();
            var roll = _rng.Next(100);
            Payment Card(decimal amount) => new()
            {
                Method = "Card", Amount = amount,
                Reference = $"Contactless •••• {1000 + _rng.Next(9000)} · auth {_rng.Next(0x100000, 0xFFFFFF):X6}"
            };
            Payment Cash(decimal amount)
            {
                var step = amount > 50 ? 50m : amount > 20 ? 10m : 5m;
                var tendered = _rng.Next(3) == 0 ? amount : Math.Ceiling(amount / step) * step;
                return new Payment { Method = "Cash", Amount = amount, Tendered = tendered, Change = tendered - amount };
            }
            if (roll < 56) payments.Add(Card(total));
            else if (roll < 86) payments.Add(Cash(total));
            else if (roll < 93 && total > 12)
            {
                var v = total > 30 ? 25m : 10m;
                payments.Add(new Payment { Method = "Voucher", Amount = v, Reference = "BO-" + (1000 + _rng.Next(9000)) + "-ALLORO" });
                payments.Add(Card(total - v));
            }
            else if (total > 16)
            {
                var half = Money.Round(total / 2);
                payments.Add(Cash(half));
                payments.Add(Card(total - half));
            }
            else payments.Add(Card(total));

            built.Add(BuildReceipt(b, payments, time, time < handover ? Store.MorningCashier : Store.Cashier));
        }

        // Two things came back during the day.
        if (built.Count > 30)
        {
            var a = built[11];
            RefundLines(a, [a.Lines[0]], false, a.Time.AddMinutes(14));
            var z = built[27];
            RefundLines(z, z.Lines.ToList(), false, z.Time.AddMinutes(6));
        }
        foreach (var r in built.AsEnumerable().Reverse()) Receipts.Add(r);

        // Two sales are parked on tickets; their stock is already off the shelf.
        void Park(string note, int minutesAgo, Customer? customer, params (string Sku, decimal Qty)[] items)
        {
            var b = new Basket { Note = note, Customer = customer };
            foreach (var (sku, qty) in items)
            {
                var p = Find(sku);
                b.Lines.Add(new BasketLine(p, qty));
                p.Stock -= qty;
            }
            b.Recalculate();
            Suspended.Add(new SuspendedSale { TicketNo = ++_ticketSeq, Time = now.AddMinutes(-minutesAgo), Basket = b });
        }
        Park("Back at five for the bread", 38, null, ("BK-101", 1), ("SA-301", 0.180m), ("CH-205", 2));
        Park("", 9, Store.Customers[2], ("BV-705", 1), ("BK-106", 2), ("PA-516", 1), ("CH-201", 0.250m));
        HasSuspended = true;
    }
}
