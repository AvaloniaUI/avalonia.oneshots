using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FauveBank.Controls;
using FauveBank.Services;

namespace FauveBank.ViewModels;

public partial class MainViewModel : ViewModelBase
{
    private readonly Dictionary<string, ViewModelBase> _pages = new();

    public MainViewModel() : this(new Ledger(AppServices.Store, DateTime.Now))
    {
    }

    public MainViewModel(Ledger ledger)
    {
        Ledger = ledger;
        MerchantLogo.Directory = ledger;
        Nav = new List<NavItem>
        {
            new("overview", "01", "Overview"),
            new("transactions", "02", "Transactions"),
            new("spending", "03", "Spending"),
            new("goals", "04", "Goals"),
            new("transfer", "05", "Transfer"),
            new("cards", "06", "Cards"),
            new("recurring", "07", "Recurring"),
            new("review", "08", "Review"),
        };
        IsPrivate = ledger.PrivateMode;
        TodayText = Money.Upper(ledger.Today.ToString("ddd d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture));
        SelectedNav = Nav[0];
        CurrentPage = Page("overview");
    }

    public Ledger Ledger { get; }
    public List<NavItem> Nav { get; }
    public string Customer => SeedData.Customer;
    public string CustomerUpper => Money.Upper(SeedData.Customer);
    public string TodayText { get; }

    [ObservableProperty]
    public partial ViewModelBase? CurrentPage { get; set; }

    [ObservableProperty]
    public partial NavItem? SelectedNav { get; set; }

    [ObservableProperty]
    public partial bool IsMenuOpen { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrivacyLabel))]
    public partial bool IsPrivate { get; set; }

    public string PrivacyLabel => IsPrivate ? "SHOW AMOUNTS" : "HIDE AMOUNTS";
    public string SectionTitle => SelectedNav is null ? "" : $"{SelectedNav.Number} · {Money.Upper(SelectedNav.Title)}";

    partial void OnIsPrivateChanged(bool value) => Ledger.SetPrivate(value);

    partial void OnSelectedNavChanged(NavItem? value)
    {
        OnPropertyChanged(nameof(SectionTitle));
        if (value is null) return;
        CurrentPage = Page(value.Key);
        IsMenuOpen = false;
    }

    private ViewModelBase Page(string key)
    {
        if (_pages.TryGetValue(key, out var page)) return page;
        page = key switch
        {
            "transactions" => new TransactionsViewModel(Ledger),
            "spending" => new SpendingViewModel(Ledger),
            "goals" => new GoalsViewModel(Ledger),
            "transfer" => new TransferViewModel(Ledger, this),
            "cards" => new CardsViewModel(Ledger),
            "recurring" => new RecurringViewModel(Ledger),
            "review" => new ReviewViewModel(Ledger),
            _ => new OverviewViewModel(Ledger, this)
        };
        _pages[key] = page;
        return page;
    }

    [RelayCommand]
    private void Navigate(string key)
    {
        SelectedNav = Nav.FirstOrDefault(n => n.Key == key) ?? Nav[0];
        IsMenuOpen = false;
    }

    [RelayCommand]
    private void ToggleMenu() => IsMenuOpen = !IsMenuOpen;

    [RelayCommand]
    private void TogglePrivacy() => IsPrivate = !IsPrivate;

    /// <summary>Opens the transaction explorer filtered to one account.</summary>
    public void ShowTransactionsFor(string? accountId)
    {
        Navigate("transactions");
        if (CurrentPage is TransactionsViewModel t) t.FocusAccount(accountId);
    }
}
