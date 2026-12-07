using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DeliPos.Models;
using DeliPos.Services;

namespace DeliPos.ViewModels;

/// <summary>The till. One view model, split by concern across partial files.</summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly Random _rng = new(8207);
    private readonly DispatcherTimer _clock;
    private int _toastSeq;
    private int _promoTick;

    public Store Store { get; } = new();
    public string Brand => Store.Brand;
    public string Terminal => Store.Terminal;
    public string Cashier => Store.Cashier;
    public string CashierInitials => string.Concat(Store.Cashier.Split(' ').Select(p => p[0]));

    public MainViewModel()
    {
        Basket = new Basket();

        Tabs.Add(new CategoryTab(null) { IsSelected = true });
        foreach (var c in Store.Categories) Tabs.Add(new CategoryTab(c));
        SelectedTab = Tabs[0];
        Frequent = Store.Products.Where(p => !p.IsOut).OrderByDescending(p => p.Popularity).Take(10).ToList();

        Promos =
        [
            new Promo { Kicker = "Stagionale", Title = "Porcini, foraged yesterday", Body = "Fresh from Borgotaro, brushed and never washed. On the produce counter while they last.", Product = Find("PR-407") },
            new Promo { Kicker = "Bundle · save €5.40", Title = "Aperitivo in Terrazza", Body = "Prosecco Col Fondo, grissini, finocchiona and olives. Everything but the terrace.", Product = Find("BN-801") },
            new Promo { Kicker = "Il Forno", Title = "Panettone, first bake", Body = "A thirty-six hour dough with candied bergamot. Reserve yours at the till.", Product = Find("BK-110") },
            new Promo { Kicker = "Carta Olivastro", Title = "A point for every euro", Body = "Join at the till and your first espresso is on the house.", Product = Find("CF-601") }
        ];
        CurrentPromo = Promos[0];

        SeedDay();
        ApplyFilter();
        ApplyHistoryFilter();
        RefreshReports();
        SeedCashCount();
        SelectedCustomer = Store.Customers[0];
        RefreshRewards();
        UpdateDisplay();

        Tick();
        _clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clock.Tick += (_, _) => Tick();
        _clock.Start();
    }

    private Product Find(string sku) => Store.Products.FirstOrDefault(p => p.Sku == sku) ?? Store.Products[0];

    // ── clock, navigation, toast ───────────────────────────────────────────────

    [ObservableProperty] public partial string ClockText { get; set; } = "";
    [ObservableProperty] public partial string DateText { get; set; } = "";

    private void Tick()
    {
        var now = DateTime.Now;
        ClockText = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        DateText = now.ToString("dddd d MMMM", CultureInfo.InvariantCulture);
        if (++_promoTick % 7 == 0)
            CurrentPromo = Promos[(Promos.IndexOf(CurrentPromo) + 1) % Promos.Count];
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTill), nameof(IsHistory), nameof(IsReport), nameof(IsDisplay), nameof(IsChrome))]
    public partial string Screen { get; set; } = "till";

    public bool IsTill => Screen == "till";
    public bool IsHistory => Screen == "history";
    public bool IsReport => Screen == "report";
    public bool IsDisplay => Screen == "display";
    /// <summary>The header and category bar are hidden while the customer display is up.</summary>
    public bool IsChrome => Screen != "display";

    [RelayCommand]
    private void Go(string screen)
    {
        IsBasketSheetOpen = false;
        if (screen == "report") RefreshReports();
        if (screen == "history") ApplyHistoryFilter();
        Screen = screen;
    }

    [ObservableProperty] public partial string ToastText { get; set; } = "";
    [ObservableProperty] public partial bool ToastVisible { get; set; }

    public async void Toast(string text)
    {
        ToastText = text;
        ToastVisible = true;
        var n = ++_toastSeq;
        await Task.Delay(2600);
        if (n == _toastSeq) ToastVisible = false;
    }

    /// <summary>Escape: closes whatever is on top.</summary>
    public void CloseTop()
    {
        if (IsPrinterOpen) IsPrinterOpen = false;
        else if (IsScanOpen) { }
        else if (IsNoteOpen) IsNoteOpen = false;
        else if (IsDiscountOpen) IsDiscountOpen = false;
        else if (IsWeighOpen) CancelWeigh();
        else if (IsLoyaltyOpen) IsLoyaltyOpen = false;
        else if (IsCheckoutOpen) CancelCheckout();
        else if (IsBasketSheetOpen) IsBasketSheetOpen = false;
        else if (IsReceiptDetailOpen) IsReceiptDetailOpen = false;
        else if (SearchText.Length > 0) SearchText = "";
    }

    public bool AnyOverlayOpen => IsPrinterOpen || IsScanOpen || IsNoteOpen || IsDiscountOpen || IsWeighOpen || IsLoyaltyOpen || IsCheckoutOpen;

    // ── catalogue ──────────────────────────────────────────────────────────────

    public ObservableCollection<CategoryTab> Tabs { get; } = [];
    public List<Product> Frequent { get; }

    /// <summary>Raised with −1 or +1 when the category changes, so the grid can slide the right way.</summary>
    public event Action<int>? CatalogueSliding;
    /// <summary>Raised when something lands in the basket, so the view can fly it there.</summary>
    public event Action<Product>? ItemAdded;

    [ObservableProperty] public partial CategoryTab SelectedTab { get; set; } = null!;
    [ObservableProperty] public partial string SearchText { get; set; } = "";
    [ObservableProperty] public partial bool HasSearch { get; set; }
    [ObservableProperty] public partial bool NoResults { get; set; }
    [ObservableProperty] public partial bool ShowFrequent { get; set; } = true;
    [ObservableProperty] public partial string HeadingTitle { get; set; } = "";
    [ObservableProperty] public partial string HeadingKicker { get; set; } = "";
    [ObservableProperty] public partial string HeadingLine { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGallery))]
    public partial bool IsCompact { get; set; }
    public bool IsGallery => !IsCompact;

    [RelayCommand] private void SetCompact(string compact) => IsCompact = compact == "1";

    [RelayCommand]
    private void SelectTab(CategoryTab? tab)
    {
        if (tab is null || tab == SelectedTab) return;
        var dir = Math.Sign(Tabs.IndexOf(tab) - Tabs.IndexOf(SelectedTab));
        foreach (var t in Tabs) t.IsSelected = t == tab;
        SelectedTab = tab;
        ApplyFilter();
        CatalogueSliding?.Invoke(dir);
    }

    partial void OnSearchTextChanged(string value)
    {
        // Searching looks across the whole shop, so step out of the open category first.
        if (value.Trim().Length > 0 && !HasSearch && SelectedTab.Category is not null)
        {
            foreach (var t in Tabs) t.IsSelected = t == Tabs[0];
            SelectedTab = Tabs[0];
        }
        ApplyFilter();
    }

    [RelayCommand] private void ClearSearch() => SearchText = "";

    private static bool Matches(Product p, string q) =>
        p.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
        || p.Origin.Contains(q, StringComparison.OrdinalIgnoreCase)
        || p.Category.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
        || p.Category.Italian.Contains(q, StringComparison.OrdinalIgnoreCase)
        || p.Sku.Contains(q, StringComparison.OrdinalIgnoreCase)
        || p.Barcode.Contains(q, StringComparison.Ordinal)
        || (p.Badge?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false);

    private void ApplyFilter()
    {
        var q = SearchText.Trim();
        var cat = SelectedTab.Category;
        var shown = 0;
        var perCategory = new Dictionary<Category, int>();
        var all = 0;
        foreach (var p in Store.Products)
        {
            var hit = q.Length == 0 || Matches(p, q);
            if (hit)
            {
                all++;
                perCategory[p.Category] = perCategory.GetValueOrDefault(p.Category) + 1;
            }
            var show = hit && (cat is null || p.Category == cat);
            if (p.IsShown != show) p.IsShown = show;
            if (show) shown++;
        }
        foreach (var t in Tabs)
            t.Count = t.Category is null ? all : perCategory.GetValueOrDefault(t.Category);

        HasSearch = q.Length > 0;
        NoResults = shown == 0;
        ShowFrequent = q.Length == 0 && cat is null;
        HeadingTitle = SelectedTab.Italian;
        HeadingKicker = (cat?.Name ?? "Every counter").ToUpperInvariant() + "  ·  " + shown + (shown == 1 ? " PRODUCT" : " PRODUCTS");
        HeadingLine = q.Length > 0
            ? (shown == 0 ? $"Nothing on the shelves matches “{q}”." : $"{shown} {(shown == 1 ? "match" : "matches")} for “{q}”.")
            : cat?.Line ?? "Eighty-two things worth carrying home, from seven counters.";
    }

    [RelayCommand]
    private void SelectProduct(Product? p)
    {
        if (p is null) return;
        if (p.IsOut)
        {
            Toast(p.Name + " is sold out");
            return;
        }
        if (p.ByWeight) OpenWeigh(p);
        else AddToBasket(p, 1);
    }

    /// <summary>Enter in the search box: a barcode or a single match goes straight to the basket.</summary>
    [RelayCommand]
    private void SubmitSearch()
    {
        var q = SearchText.Trim();
        if (q.Length == 0) return;
        var exact = Store.Products.FirstOrDefault(p => p.Barcode == q || p.Sku.Equals(q, StringComparison.OrdinalIgnoreCase));
        var shown = Store.Products.Where(p => p.IsShown).Take(2).ToList();
        var pick = exact ?? (shown.Count == 1 ? shown[0] : null);
        if (pick is null)
        {
            Toast(shown.Count == 0 ? "No product matches that" : "More than one match — tap the one you want");
            return;
        }
        SearchText = "";
        SelectProduct(pick);
    }

    // ── simulated barcode scanner ──────────────────────────────────────────────

    [ObservableProperty] public partial bool IsScanOpen { get; set; }
    [ObservableProperty] public partial bool ScanFound { get; set; }
    [ObservableProperty] public partial string ScanStatus { get; set; } = "";
    [ObservableProperty] public partial Product? ScannedProduct { get; set; }

    private Product RandomInStock(bool fixedOnly = false)
    {
        var pool = Store.Products.Where(p => !p.IsOut && (!fixedOnly || !p.ByWeight)).ToList();
        return pool[_rng.Next(pool.Count)];
    }

    [RelayCommand]
    private async Task Scan()
    {
        if (IsScanOpen) return;
        ScanFound = false;
        ScannedProduct = null;
        ScanStatus = "Hold the barcode under the reader…";
        IsScanOpen = true;
        await Task.Delay(1250);
        var p = RandomInStock();
        ScannedProduct = p;
        ScanStatus = p.Barcode;
        ScanFound = true;
        await Task.Delay(1000);
        IsScanOpen = false;
        SelectProduct(p);
    }
}
