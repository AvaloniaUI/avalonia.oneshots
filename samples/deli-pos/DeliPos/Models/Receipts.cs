using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DeliPos.Models;

public partial class ReceiptLine : ObservableObject
{
    public required Product Product { get; init; }
    public required decimal Quantity { get; init; }
    public required decimal Gross { get; init; }
    public required decimal Discount { get; init; }
    /// <summary>What the customer paid for this line after every discount.</summary>
    public required decimal Total { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMark))]
    public partial bool IsRefunded { get; set; }

    [ObservableProperty]
    public partial bool IsMarked { get; set; }

    public bool CanMark => !IsRefunded;
    public string Name => Product.Name;
    public bool HasDiscount => Discount > 0;
    public string QtyText => Product.ByWeight
        ? Quantity.ToString("0.000", CultureInfo.InvariantCulture) + " kg"
        : Quantity.ToString("0", CultureInfo.InvariantCulture) + " ×";
    public string DetailText => Product.ByWeight ? "× " + Money.F(Product.Price) + "/kg" : Money.F(Product.Price);
    public string GrossText => Money.F(Gross);
    public string TotalText => Money.F(Total);
    public string DiscountText => "discount " + Money.F(-Discount);
}

public sealed class Payment
{
    public required string Method { get; init; }   // Card, Cash, Voucher
    public required decimal Amount { get; init; }
    public decimal Tendered { get; init; }
    public decimal Change { get; init; }
    public string Reference { get; init; } = "";
    public GiftVoucher? Voucher { get; init; }
    public string AmountText => Money.F(Amount);
    public string Label => Method switch
    {
        "Cash" => Change > 0 ? $"Cash · tendered {Money.F(Tendered)} · change {Money.F(Change)}" : "Cash",
        _ => Method + (Reference.Length > 0 ? " · " + Reference : "")
    };
}

public sealed class Refund
{
    public required DateTime Time { get; init; }
    public required decimal Amount { get; init; }
    public required string Method { get; init; }
    public required string Cashier { get; init; }
    public string Label => $"Refund to {Method.ToLowerInvariant()} · {Time:HH:mm} · {Cashier}";
    public string AmountText => Money.F(-Amount);
}

public partial class Receipt : ObservableObject
{
    public required int Number { get; init; }
    public required DateTime Time { get; init; }
    public required string Cashier { get; init; }
    public required string Terminal { get; init; }
    public required IReadOnlyList<ReceiptLine> Lines { get; init; }
    public required IReadOnlyList<TaxLine> TaxLines { get; init; }
    public required IReadOnlyList<Payment> Payments { get; init; }
    public ObservableCollection<Refund> Refunds { get; } = [];
    public required decimal Subtotal { get; init; }
    public required decimal DiscountTotal { get; init; }
    public required decimal Total { get; init; }
    public string Note { get; init; } = "";
    public string? CustomerName { get; init; }
    public int PointsEarned { get; init; }
    public int PointsRedeemed { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRefunded), nameof(IsFullyRefunded), nameof(StatusText), nameof(RefundedText), nameof(NetText), nameof(CanRefund))]
    public partial decimal RefundedTotal { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string NumberText => "Nº " + Number.ToString("000000", CultureInfo.InvariantCulture);
    public string TimeText => Time.ToString("HH:mm", CultureInfo.InvariantCulture);
    public string DateText => Time.ToString("ddd d MMM yyyy · HH:mm", CultureInfo.InvariantCulture);
    public string TotalText => Money.F(Total);
    public string SubtotalText => Money.F(Subtotal);
    public string DiscountText => Money.F(-DiscountTotal);
    public bool HasDiscount => DiscountTotal > 0;
    public bool HasNote => Note.Length > 0;
    public bool HasCustomer => CustomerName is not null;
    public string CustomerText => CustomerName is null ? "" : CustomerName + (PointsEarned > 0 ? $" · +{PointsEarned} pt" : "");
    public string ItemsText => Lines.Count == 1 ? "1 line" : Lines.Count + " lines";
    public string MethodText => string.Join(" + ", Payments.Select(p => p.Method).Distinct());
    public string PrimaryMethod => Payments.OrderByDescending(p => p.Amount).FirstOrDefault()?.Method ?? "Cash";
    public bool IsSplit => Payments.Count > 1;
    public bool IsRefunded => RefundedTotal > 0;
    public bool IsFullyRefunded => RefundedTotal >= Total && Total > 0;
    public bool CanRefund => RefundedTotal < Total;
    public string StatusText => IsFullyRefunded ? "Refunded" : IsRefunded ? "Part refunded" : "Paid";
    public string RefundedText => Money.F(-RefundedTotal);
    public string NetText => Money.F(Total - RefundedTotal);
    public decimal ChangeGiven => Payments.Sum(p => p.Change);
    public bool HasChange => ChangeGiven > 0;
    public string ChangeText => Money.F(ChangeGiven);
    public string FirstItems
    {
        get
        {
            var names = Lines.Take(2).Select(l => l.Name).ToList();
            var more = Lines.Count - names.Count;
            return string.Join(", ", names) + (more > 0 ? $" +{more} more" : "");
        }
    }
}

public partial class GiftVoucher : ObservableObject
{
    public required string Code { get; init; }
    public required string Occasion { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(BalanceText), nameof(IsSpent))]
    public partial decimal Balance { get; set; }

    public string BalanceText => Money.F(Balance);
    public bool IsSpent => Balance <= 0;
}

public sealed class PastPurchase
{
    public required DateTime Date { get; init; }
    public required string Summary { get; init; }
    public required decimal Total { get; init; }
    public string DateText => Date.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
    public string TotalText => Money.F(Total);
    public string PointsText => "+" + (int)Math.Floor(Total) + " pt";
}

public partial class Customer : ObservableObject
{
    public required string Name { get; init; }
    public required string CardNo { get; init; }
    public required string Since { get; init; }
    public required string Favourite { get; init; }
    public required string Town { get; init; }
    public ObservableCollection<PastPurchase> History { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PointsText), nameof(Tier), nameof(TierProgress), nameof(TierHint))]
    public partial int Points { get; set; }

    [ObservableProperty]
    public partial bool IsShown { get; set; } = true;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string FirstName => Name.Split(' ')[0];
    public string Initials => string.Concat(Name.Split(' ').Take(2).Select(p => p[0]));
    public string PointsText => Points.ToString("#,##0", CultureInfo.InvariantCulture);
    public string Tier => Points >= 2000 ? "Intenditore" : Points >= 800 ? "Buongustaio" : "Amico";
    public double TierProgress => Points >= 2000 ? 1 : Points >= 800 ? (Points - 800) / 1200.0 : Points / 800.0;
    public string TierHint => Points >= 2000 ? "Highest tier reached"
        : Points >= 800 ? (2000 - Points) + " pt to Intenditore" : (800 - Points) + " pt to Buongustaio";
    public decimal LifetimeSpend => History.Sum(h => h.Total);
    public string LifetimeText => Money.F(LifetimeSpend);
    public string VisitsText => History.Count + " visits";
}

/// <summary>A reward as offered to the selected customer, with its availability worked out.</summary>
public sealed class RewardOffer
{
    public required Reward Reward { get; init; }
    public required bool CanApply { get; init; }
    public required bool IsApplied { get; init; }
    public required string Status { get; init; }
    public bool IsLocked => !CanApply && !IsApplied;
}

/// <summary>Data point for the Pro charts. The chart reads these properties by name.</summary>
public sealed class ChartPoint
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(ChartPoint))]
    public ChartPoint(string label, double value)
    {
        Label = label;
        Value = value;
    }

    public string Label { get; }
    public double Value { get; }
}

public sealed class ReportRow
{
    public required string Label { get; init; }
    public string Detail { get; init; } = "";
    public required string Value { get; init; }
    public string Share { get; init; } = "";
    public double Fraction { get; init; }
    public IBrush? Brush { get; init; }
    public Product? Product { get; init; }
    public string Rank { get; init; } = "";
    public bool HasProduct => Product is not null;
}

public sealed class Kpi
{
    public required string Label { get; init; }
    public required string Value { get; init; }
    public string Detail { get; init; } = "";
}

public partial class DenomCount : ObservableObject
{
    public required decimal Value { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TotalText))]
    public partial int Count { get; set; }

    public bool IsNote => Value >= 5;
    public string Label => Value >= 1 ? "€" + Value.ToString("0", CultureInfo.InvariantCulture)
        : (Value * 100).ToString("0", CultureInfo.InvariantCulture) + "c";
    public decimal Total => Value * Count;
    public string TotalText => Money.Plain(Total);
}

public sealed class TareOption
{
    public required string Name { get; init; }
    public required double Grams { get; init; }
    public string GramsText => Grams == 0 ? "0 g" : Grams.ToString("0", CultureInfo.InvariantCulture) + " g";
}

public sealed class Promo
{
    public required string Kicker { get; init; }
    public required string Title { get; init; }
    public required string Body { get; init; }
    public required Product Product { get; init; }
}
