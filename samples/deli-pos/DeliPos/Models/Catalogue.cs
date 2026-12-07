using System;
using System.Globalization;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DeliPos.Models;

/// <summary>Formatting shared by every screen so a price never appears in two shapes.</summary>
public static class Money
{
    public static string F(decimal v) => (v < 0 ? "−€" : "€") + Math.Abs(v).ToString("#,##0.00", CultureInfo.InvariantCulture);
    public static string Plain(decimal v) => v.ToString("#,##0.00", CultureInfo.InvariantCulture);
    public static decimal Round(decimal v) => Math.Round(v, 2, MidpointRounding.AwayFromZero);
    public static string Kg(decimal kg) => kg.ToString("0.000", CultureInfo.InvariantCulture) + " kg";
    public static string Pct(decimal fraction) => (fraction * 100m).ToString("0.#", CultureInfo.InvariantCulture) + "%";
}

public sealed class Category
{
    public Category(string id, string name, string italian, string accent, string art, string line)
    {
        Id = id;
        Name = name;
        Italian = italian;
        Accent = Color.Parse(accent);
        Art = art;
        Line = line;
        AccentBrush = new ImmutableSolidColorBrush(Accent);
        TintBrush = new ImmutableSolidColorBrush(Color.FromArgb(0x26, Accent.R, Accent.G, Accent.B));
    }

    public string Id { get; }
    public string Name { get; }
    public string Italian { get; }
    public Color Accent { get; }
    public string Art { get; }
    /// <summary>One editorial line shown under the heading when the category is open.</summary>
    public string Line { get; }
    public IBrush AccentBrush { get; }
    public IBrush TintBrush { get; }
}

public enum StockLevel { Good, Low, Out }

public partial class Product : ObservableObject
{
    public required string Sku { get; init; }
    public required string Barcode { get; init; }
    public required string Name { get; init; }
    public required string Origin { get; init; }
    public required string Description { get; init; }
    public required Category Category { get; init; }
    /// <summary>Price per piece, or per kilogram when <see cref="ByWeight"/> is set. VAT included.</summary>
    public required decimal Price { get; init; }
    public bool ByWeight { get; init; }
    public string Unit { get; init; } = "each";
    public required decimal TaxRate { get; init; }
    public required string Art { get; init; }
    public Color C1 { get; init; }
    public Color C2 { get; init; }
    public string? Badge { get; init; }
    public string? Variant { get; init; }
    public int Popularity { get; init; }

    /// <summary>Units (or kilograms) still free to sell: on-hand stock minus what sits in open baskets.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StockText), nameof(Level), nameof(IsOut), nameof(IsLow), nameof(IsGood))]
    public partial decimal Stock { get; set; }

    [ObservableProperty]
    public partial bool IsShown { get; set; } = true;

    public string PriceText => Money.F(Price);
    public string UnitText => ByWeight ? "per kg" : Unit;
    public bool HasBadge => Badge is not null;
    public bool HasVariant => Variant is not null;
    public IBrush AccentBrush => Category.AccentBrush;
    public IBrush TintBrush => Category.TintBrush;
    public string CategoryName => Category.Name;

    public StockLevel Level => Stock <= 0 ? StockLevel.Out
        : Stock <= (ByWeight ? 0.8m : 4m) ? StockLevel.Low : StockLevel.Good;
    public bool IsOut => Level == StockLevel.Out;
    public bool IsLow => Level == StockLevel.Low;
    public bool IsGood => Level == StockLevel.Good;

    public string StockText => IsOut ? "Sold out"
        : ByWeight ? Stock.ToString("0.0", CultureInfo.InvariantCulture) + " kg"
        : Stock.ToString("0", CultureInfo.InvariantCulture) + (IsLow ? " left" : " in stock");
}

public partial class CategoryTab : ObservableObject
{
    public CategoryTab(Category? category)
    {
        Category = category;
    }

    public Category? Category { get; }
    public string Name => Category?.Name ?? "Tutto";
    public string Italian => Category?.Italian ?? "The whole counter";
    public string Art => Category?.Art ?? "cat-all";
    public Color Accent => Category?.Accent ?? Color.Parse("#B5532F");
    public IBrush AccentBrush => Category?.AccentBrush ?? new ImmutableSolidColorBrush(Color.Parse("#B5532F"));
    public IBrush TintBrush => Category?.TintBrush ?? new ImmutableSolidColorBrush(Color.Parse("#26B5532F"));

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial int Count { get; set; }
}
