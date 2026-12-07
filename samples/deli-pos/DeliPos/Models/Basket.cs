using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DeliPos.Models;

public partial class BasketLine : ObservableObject
{
    public BasketLine(Product product, decimal quantity)
    {
        Product = product;
        Quantity = quantity;
    }

    public Product Product { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Gross), nameof(DiscountAmount), nameof(Total), nameof(QtyText), nameof(GrossText), nameof(TotalText), nameof(DiscountText))]
    public partial decimal Quantity { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiscountAmount), nameof(Total), nameof(TotalText), nameof(HasDiscount), nameof(DiscountText),
        nameof(IsDisc0), nameof(IsDisc5), nameof(IsDisc10), nameof(IsDisc20))]
    public partial decimal DiscountPct { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public decimal Gross => Money.Round(Product.Price * Quantity);
    public decimal DiscountAmount => Money.Round(Gross * DiscountPct);
    public decimal Total => Gross - DiscountAmount;
    public bool HasDiscount => DiscountPct > 0;
    public bool IsDisc0 => DiscountPct == 0m;
    public bool IsDisc5 => DiscountPct == 0.05m;
    public bool IsDisc10 => DiscountPct == 0.10m;
    public bool IsDisc20 => DiscountPct == 0.20m;

    public string QtyText => Product.ByWeight
        ? Quantity.ToString("0.000", CultureInfo.InvariantCulture)
        : Quantity.ToString("0", CultureInfo.InvariantCulture) + " ×";
    public string DetailText => Product.ByWeight
        ? "kg × " + Money.F(Product.Price) + "/kg"
        : Money.F(Product.Price) + " · " + Product.Unit;
    public string GrossText => Money.F(Gross);
    public string TotalText => Money.F(Total);
    public string DiscountText => "Line discount " + Money.Pct(DiscountPct) + "   " + Money.F(-DiscountAmount);
    public string StepText => Product.ByWeight ? "50 g" : "1";
}

public enum RewardKind { AmountOff, PercentOff }

public sealed class Reward
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required int Cost { get; init; }
    public required RewardKind Kind { get; init; }
    public required decimal Value { get; init; }
    public string CostText => Cost.ToString("#,##0", CultureInfo.InvariantCulture) + " pt";
    public string ValueText => Kind == RewardKind.AmountOff ? Money.F(Value) + " off" : Money.Pct(Value) + " off";
}

public partial class AppliedReward : ObservableObject
{
    public AppliedReward(Reward reward, Customer customer)
    {
        Reward = reward;
        Customer = customer;
    }

    public Reward Reward { get; }
    public Customer Customer { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AmountText))]
    public partial decimal Amount { get; set; }

    public string AmountText => Money.F(-Amount);
    public string Label => Reward.Name + " · " + Reward.CostText;
}

public sealed class TaxLine
{
    public required decimal Rate { get; init; }
    public required decimal Gross { get; init; }
    public decimal Net => Money.Round(Gross / (1 + Rate));
    public decimal Tax => Gross - Net;
    public string RateText => "IVA " + Money.Pct(Rate);
    public string NetText => Money.Plain(Net);
    public string TaxText => Money.Plain(Tax);
    public string GrossText => Money.Plain(Gross);
}

/// <summary>One line of a basket after every basket-level discount has been spread across the lines.</summary>
public readonly record struct SettledLine(BasketLine Line, decimal Discount, decimal Total);

/// <summary>
/// A sale in progress. All money maths lives here so the live receipt, the checkout,
/// the stored receipt and the sales reports are derived from one calculation.
/// </summary>
public partial class Basket : ObservableObject
{
    public ObservableCollection<BasketLine> Lines { get; } = [];
    public ObservableCollection<AppliedReward> Rewards { get; } = [];
    public ObservableCollection<TaxLine> TaxLines { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNote))]
    public partial string Note { get; set; } = "";

    /// <summary>Whole-basket percentage discount, 0–1.</summary>
    public decimal DiscountPct { get; set; }
    /// <summary>Whole-basket money-off discount.</summary>
    public decimal DiscountFixed { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasCustomer))]
    public partial Customer? Customer { get; set; }

    [ObservableProperty] public partial decimal Subtotal { get; set; }
    [ObservableProperty] public partial decimal LineDiscounts { get; set; }
    [ObservableProperty] public partial decimal BasketDiscount { get; set; }
    [ObservableProperty] public partial decimal RewardDiscount { get; set; }
    [ObservableProperty] public partial decimal DiscountTotal { get; set; }
    [ObservableProperty] public partial decimal Total { get; set; }
    [ObservableProperty] public partial decimal TaxTotal { get; set; }
    [ObservableProperty] public partial int ItemCount { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; } = true;
    [ObservableProperty] public partial bool HasLines { get; set; }
    [ObservableProperty] public partial bool HasLineDiscounts { get; set; }
    [ObservableProperty] public partial bool HasBasketDiscount { get; set; }
    [ObservableProperty] public partial bool HasDiscounts { get; set; }
    [ObservableProperty] public partial string BasketDiscountLabel { get; set; } = "";
    [ObservableProperty] public partial string ItemCountText { get; set; } = "No items";
    [ObservableProperty] public partial int PointsToEarn { get; set; }

    public bool HasNote => Note.Length > 0;
    public bool HasCustomer => Customer is not null;

    public void Recalculate()
    {
        var subtotal = Lines.Sum(l => l.Gross);
        var lineDisc = Lines.Sum(l => l.DiscountAmount);
        var afterLines = subtotal - lineDisc;

        var basketDisc = DiscountPct > 0 ? Money.Round(afterLines * DiscountPct) : Math.Min(DiscountFixed, afterLines);
        var remaining = afterLines - basketDisc;

        decimal rewardDisc = 0;
        foreach (var r in Rewards)
        {
            var wanted = r.Reward.Kind == RewardKind.AmountOff ? r.Reward.Value : Money.Round(remaining * r.Reward.Value);
            r.Amount = Math.Min(wanted, remaining);
            remaining -= r.Amount;
            rewardDisc += r.Amount;
        }

        Subtotal = subtotal;
        LineDiscounts = lineDisc;
        BasketDiscount = basketDisc;
        RewardDiscount = rewardDisc;
        DiscountTotal = lineDisc + basketDisc + rewardDisc;
        Total = remaining;
        HasLineDiscounts = lineDisc > 0;
        HasBasketDiscount = basketDisc > 0;
        HasDiscounts = DiscountTotal > 0;
        BasketDiscountLabel = DiscountPct > 0 ? "Basket discount " + Money.Pct(DiscountPct) : "Basket discount";

        var pieces = Lines.Count(l => l.Product.ByWeight) + (int)Lines.Where(l => !l.Product.ByWeight).Sum(l => l.Quantity);
        ItemCount = pieces;
        IsEmpty = Lines.Count == 0;
        HasLines = Lines.Count > 0;
        ItemCountText = pieces == 0 ? "No items" : pieces == 1 ? "1 item" : pieces + " items";
        PointsToEarn = (int)Math.Floor(Total);

        TaxLines.Clear();
        decimal tax = 0;
        foreach (var g in Settle().GroupBy(s => s.Line.Product.TaxRate).OrderBy(g => g.Key))
        {
            var t = new TaxLine { Rate = g.Key, Gross = g.Sum(s => s.Total) };
            TaxLines.Add(t);
            tax += t.Tax;
        }
        TaxTotal = tax;
    }

    /// <summary>
    /// Spreads the basket discount and rewards across the lines in proportion to their value,
    /// giving the last line the rounding remainder so the lines always add up to <see cref="Total"/>.
    /// </summary>
    public List<SettledLine> Settle()
    {
        var result = new List<SettledLine>(Lines.Count);
        var afterLines = Lines.Sum(l => l.Total);
        var shared = BasketDiscount + RewardDiscount;
        decimal given = 0;
        for (var i = 0; i < Lines.Count; i++)
        {
            var l = Lines[i];
            decimal share;
            if (shared == 0 || afterLines == 0) share = 0;
            else if (i == Lines.Count - 1) share = shared - given;
            else share = Math.Min(l.Total, Money.Round(shared * l.Total / afterLines));
            given += share;
            result.Add(new SettledLine(l, l.DiscountAmount + share, l.Total - share));
        }
        return result;
    }
}

public sealed class SuspendedSale
{
    public required int TicketNo { get; init; }
    public required DateTime Time { get; init; }
    public required Basket Basket { get; init; }
    public string TicketText => "Nº " + TicketNo.ToString("00", CultureInfo.InvariantCulture);
    public string TimeText => Time.ToString("HH:mm", CultureInfo.InvariantCulture);
    public string TotalText => Money.F(Basket.Total);
    public string ItemsText => Basket.ItemCountText;
    public string Label => Basket.Customer?.FirstName
        ?? (Basket.HasNote ? Basket.Note : Basket.Lines.FirstOrDefault()?.Product.Name ?? "Basket");
}
