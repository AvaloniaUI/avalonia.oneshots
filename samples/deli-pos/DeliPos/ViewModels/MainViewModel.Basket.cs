using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeliPos.Models;
using DeliPos.Services;

namespace DeliPos.ViewModels;

public partial class MainViewModel
{
    // ── the open sale ──────────────────────────────────────────────────────────

    [ObservableProperty] public partial Basket Basket { get; set; } = null!;
    [ObservableProperty] public partial BasketLine? SelectedLine { get; set; }
    [ObservableProperty] public partial BasketLine? LastLine { get; set; }
    /// <summary>Narrow layouts show the receipt as a sheet; this opens it.</summary>
    [ObservableProperty] public partial bool IsBasketSheetOpen { get; set; }

    public ObservableCollection<SuspendedSale> Suspended { get; } = [];
    [ObservableProperty] public partial bool HasSuspended { get; set; }
    private int _ticketSeq;

    partial void OnBasketChanged(Basket value)
    {
        SelectedLine = null;
        LastLine = value.Lines.LastOrDefault();
        foreach (var l in value.Lines) l.IsSelected = false;
        Recalc();
    }

    /// <summary>Everything that depends on the basket is refreshed from here, and only from here.</summary>
    private void Recalc()
    {
        Basket.Recalculate();
        RefreshRewards();
        UpdateDisplay();
    }

    private bool AddToBasket(Product p, decimal qty, bool announce = true)
    {
        if (p.Stock < qty)
        {
            Toast(p.IsOut ? p.Name + " is sold out" : $"Only {p.StockText} of {p.Name}");
            return false;
        }
        var line = p.ByWeight ? null : Basket.Lines.FirstOrDefault(l => l.Product == p);
        if (line is null)
        {
            line = new BasketLine(p, qty);
            Basket.Lines.Add(line);
        }
        else line.Quantity += qty;
        p.Stock -= qty;
        LastLine = line;
        Recalc();
        if (announce) ItemAdded?.Invoke(p);
        return true;
    }

    [RelayCommand] private void ToggleBasketSheet() => IsBasketSheetOpen = !IsBasketSheetOpen;

    [RelayCommand]
    private void SelectLine(BasketLine? line)
    {
        if (line is null) return;
        var open = !line.IsSelected;
        foreach (var l in Basket.Lines) l.IsSelected = false;
        line.IsSelected = open;
        SelectedLine = open ? line : null;
    }

    [RelayCommand]
    private void IncLine(BasketLine? line)
    {
        if (line is null) return;
        var step = line.Product.ByWeight ? 0.05m : 1m;
        if (line.Product.Stock < step)
        {
            Toast("No more " + line.Product.Name + " in stock");
            return;
        }
        line.Product.Stock -= step;
        line.Quantity += step;
        LastLine = line;
        Recalc();
    }

    [RelayCommand]
    private void DecLine(BasketLine? line)
    {
        if (line is null) return;
        var step = line.Product.ByWeight ? 0.05m : 1m;
        if (line.Quantity - step < (line.Product.ByWeight ? 0.005m : 1m))
        {
            RemoveLine(line);
            return;
        }
        line.Product.Stock += step;
        line.Quantity -= step;
        LastLine = line;
        Recalc();
    }

    [RelayCommand]
    private void RemoveLine(BasketLine? line)
    {
        if (line is null || !Basket.Lines.Remove(line)) return;
        line.Product.Stock += line.Quantity;
        if (SelectedLine == line) SelectedLine = null;
        LastLine = Basket.Lines.LastOrDefault();
        Recalc();
        Toast(line.Product.Name + " removed");
    }

    [RelayCommand]
    private void LineDiscount(string pct)
    {
        if (SelectedLine is null) return;
        SelectedLine.DiscountPct = decimal.Parse(pct, System.Globalization.CultureInfo.InvariantCulture);
        Recalc();
    }

    [RelayCommand]
    private void VoidSale()
    {
        if (Basket.IsEmpty)
        {
            Toast("There is nothing to void");
            return;
        }
        foreach (var l in Basket.Lines) l.Product.Stock += l.Quantity;
        Basket = new Basket();
        Toast("Sale voided · stock returned to the shelf");
    }

    // ── basket discount ────────────────────────────────────────────────────────

    [ObservableProperty] public partial bool IsDiscountOpen { get; set; }
    [ObservableProperty] public partial string DiscountSummary { get; set; } = "No basket discount";

    [RelayCommand]
    private void OpenDiscount()
    {
        if (Basket.IsEmpty)
        {
            Toast("Add something before discounting");
            return;
        }
        UpdateDiscountSummary();
        IsDiscountOpen = true;
    }

    private void UpdateDiscountSummary() =>
        DiscountSummary = Basket.DiscountPct > 0 ? $"{Money.Pct(Basket.DiscountPct)} off the basket · {Money.F(-Basket.BasketDiscount)}"
            : Basket.DiscountFixed > 0 ? $"{Money.F(Basket.BasketDiscount)} off the basket"
            : "No basket discount";

    [RelayCommand]
    private void BasketPct(string pct)
    {
        Basket.DiscountFixed = 0;
        Basket.DiscountPct = decimal.Parse(pct, System.Globalization.CultureInfo.InvariantCulture);
        Recalc();
        UpdateDiscountSummary();
        IsDiscountOpen = false;
        Toast(Basket.DiscountPct > 0 ? DiscountSummary : "Basket discount cleared");
    }

    [RelayCommand]
    private void BasketFixed(string amount)
    {
        Basket.DiscountPct = 0;
        Basket.DiscountFixed = decimal.Parse(amount, System.Globalization.CultureInfo.InvariantCulture);
        Recalc();
        UpdateDiscountSummary();
        IsDiscountOpen = false;
        Toast(DiscountSummary);
    }

    [RelayCommand] private void CloseDiscount() => IsDiscountOpen = false;

    // ── note ───────────────────────────────────────────────────────────────────

    [ObservableProperty] public partial bool IsNoteOpen { get; set; }
    [ObservableProperty] public partial string NoteDraft { get; set; } = "";

    [RelayCommand]
    private void OpenNote()
    {
        NoteDraft = Basket.Note;
        IsNoteOpen = true;
    }

    [RelayCommand]
    private void QuickNote(string text) =>
        NoteDraft = NoteDraft.Trim().Length == 0 ? text : NoteDraft.TrimEnd().TrimEnd('.') + ". " + text;

    [RelayCommand]
    private void SaveNote()
    {
        Basket.Note = NoteDraft.Trim();
        IsNoteOpen = false;
        if (Basket.HasNote) Toast("Note added to the receipt");
    }

    [RelayCommand]
    private void ClearNote()
    {
        NoteDraft = "";
        Basket.Note = "";
        IsNoteOpen = false;
    }

    [RelayCommand] private void CloseNote() => IsNoteOpen = false;

    // ── suspended sales ────────────────────────────────────────────────────────

    [RelayCommand]
    private void Hold()
    {
        if (Basket.IsEmpty)
        {
            Toast("Nothing to put on hold");
            return;
        }
        Suspended.Add(new SuspendedSale { TicketNo = ++_ticketSeq, Time = DateTime.Now, Basket = Basket });
        HasSuspended = true;
        Basket = new Basket();
        Toast($"Sale parked on ticket Nº {_ticketSeq:00}");
    }

    [RelayCommand]
    private void Restore(SuspendedSale? ticket)
    {
        if (ticket is null || !Suspended.Remove(ticket)) return;
        if (!Basket.IsEmpty)
            Suspended.Add(new SuspendedSale { TicketNo = ++_ticketSeq, Time = DateTime.Now, Basket = Basket });
        HasSuspended = Suspended.Count > 0;
        Basket = ticket.Basket;
        Toast($"Ticket {ticket.TicketText} is back on the till");
    }

    // ── weighing ───────────────────────────────────────────────────────────────

    [ObservableProperty] public partial bool IsWeighOpen { get; set; }
    [ObservableProperty] public partial Product? WeighProduct { get; set; }
    [ObservableProperty] public partial double GrossGrams { get; set; }
    [ObservableProperty] public partial double TareGrams { get; set; }
    [ObservableProperty] public partial decimal NetKg { get; set; }
    [ObservableProperty] public partial decimal WeighPrice { get; set; }
    [ObservableProperty] public partial bool IsStable { get; set; } = true;
    [ObservableProperty] public partial string ScaleStatus { get; set; } = "Stable";
    [ObservableProperty] public partial string TareText { get; set; } = "Tare 0 g";
    [ObservableProperty] public partial string GrossText { get; set; } = "Gross 0 g";
    [ObservableProperty] public partial string WeighStockText { get; set; } = "";
    [ObservableProperty] public partial bool CanConfirmWeigh { get; set; }
    private int _weighRun;
    private double _settleTarget;

    partial void OnGrossGramsChanged(double value) => UpdateWeigh();
    partial void OnTareGramsChanged(double value) => UpdateWeigh();

    private void UpdateWeigh()
    {
        var p = WeighProduct;
        var net = Math.Max(0, GrossGrams - TareGrams);
        NetKg = Math.Round((decimal)net / 1000m, 3);
        WeighPrice = p is null ? 0 : Money.Round(p.Price * NetKg);
        TareText = $"Tare {TareGrams:0} g";
        GrossText = $"Gross {GrossGrams:0} g";
        var over = p is not null && NetKg > p.Stock;
        CanConfirmWeigh = p is not null && NetKg >= 0.005m && !over;
        WeighStockText = p is null ? "" : over ? $"Only {p.Stock:0.000} kg left on the counter" : $"{p.Stock:0.000} kg on the counter";
    }

    private void OpenWeigh(Product p)
    {
        WeighProduct = p;
        TareGrams = Store.Tares[1].Grams;
        GrossGrams = 0;
        UpdateWeigh();
        IsWeighOpen = true;
        _ = PlaceItem();
    }

    private async Task SettleTo(double grams)
    {
        var run = ++_weighRun;
        var from = GrossGrams;
        grams = Math.Clamp(grams, 0, 3000);
        _settleTarget = Math.Round(grams);
        IsStable = false;
        ScaleStatus = "Settling…";
        await Tween.Run(620, t =>
        {
            if (run == _weighRun) GrossGrams = Math.Round(Math.Max(0, from + (grams - from) * t));
        }, Tween.OutBack);
        if (run != _weighRun) return;
        GrossGrams = Math.Round(grams);
        IsStable = true;
        ScaleStatus = "Stable";
    }

    /// <summary>Drops a believable portion on the pan.</summary>
    [RelayCommand]
    private Task PlaceItem()
    {
        var p = WeighProduct;
        if (p is null) return Task.CompletedTask;
        var max = Math.Min(650, (double)p.Stock * 1000);
        var portion = Math.Max(20, Math.Min(max, 140 + _rng.Next(48) * 10));
        return SettleTo(portion + TareGrams);
    }

    [RelayCommand] private Task Portion(string grams) => SettleTo(double.Parse(grams, System.Globalization.CultureInfo.InvariantCulture) + TareGrams);
    [RelayCommand] private Task Nudge(string grams) => SettleTo(GrossGrams + double.Parse(grams, System.Globalization.CultureInfo.InvariantCulture));

    [RelayCommand]
    private void SelectTare(TareOption? t)
    {
        if (t is null) return;
        // Swap the container under the food: the net weight stays where it was.
        // If the pan is still settling, finish the move first rather than freezing it half way.
        var net = Math.Max(0, (IsStable ? GrossGrams : _settleTarget) - TareGrams);
        _weighRun++;
        TareGrams = t.Grams;
        GrossGrams = net + t.Grams;
        IsStable = true;
        ScaleStatus = "Stable";
    }

    /// <summary>The TARE key: whatever is on the pan now reads as zero.</summary>
    [RelayCommand]
    private void TareNow()
    {
        _weighRun++;
        if (!IsStable) GrossGrams = _settleTarget;
        TareGrams = GrossGrams;
        IsStable = true;
        ScaleStatus = "Tared";
    }

    [RelayCommand]
    private void ClearTare()
    {
        _weighRun++;
        TareGrams = 0;
        ScaleStatus = "Stable";
    }

    [RelayCommand]
    private void ConfirmWeigh()
    {
        var p = WeighProduct;
        if (p is null) return;
        if (!CanConfirmWeigh)
        {
            Toast(NetKg < 0.005m ? "Nothing on the scale yet" : WeighStockText);
            return;
        }
        _weighRun++;
        IsWeighOpen = false;
        AddToBasket(p, NetKg);
    }

    [RelayCommand]
    private void CancelWeigh()
    {
        _weighRun++;
        IsWeighOpen = false;
    }
}
