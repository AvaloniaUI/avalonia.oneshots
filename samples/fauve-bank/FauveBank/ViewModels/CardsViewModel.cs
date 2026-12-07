using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using FauveBank.Models;
using FauveBank.Services;

namespace FauveBank.ViewModels;

public partial class CardVm : ObservableObject
{
    private readonly Ledger _ledger;
    private bool _loading = true;

    public CardVm(CardState state, Ledger ledger)
    {
        State = state;
        _ledger = ledger;
        Frozen = state.Frozen;
        Contactless = state.Contactless;
        Online = state.Online;
        Limit = (double)state.Limit;
        LimitAmount = state.Limit;
        _loading = false;
        Sync();
    }

    public CardState State { get; }
    public string Name => State.Name;
    public string NameUpper => Money.Upper(State.Name);
    public string Form => State.Form;
    public string Last4 => State.Last4;
    public string Expiry => State.Expiry;
    public int Style => State.Style;
    public bool IsLight => State.Style is 2 or 3 or 5;
    public bool IsVirtual => State.Form == "VIRTUAL";
    public bool IsPhysical => !IsVirtual;
    public double LimitMax => (double)State.LimitMax;
    public string AccountName => Money.Upper("Draws on " + _ledger.Account(State.AccountId).Name);
    public string Holder => Money.Upper(SeedData.Customer);

    [ObservableProperty] public partial bool IsSelected { get; set; }
    [ObservableProperty] public partial bool Frozen { get; set; }
    [ObservableProperty] public partial bool Contactless { get; set; }
    [ObservableProperty] public partial bool Online { get; set; }
    [ObservableProperty] public partial double Limit { get; set; }
    [ObservableProperty] public partial decimal LimitAmount { get; set; }
    [ObservableProperty] public partial decimal Spent { get; set; }
    [ObservableProperty] public partial decimal Remaining { get; set; }
    [ObservableProperty] public partial double Used { get; set; }
    [ObservableProperty] public partial bool ShowDetails { get; set; }
    [ObservableProperty] public partial string Number { get; set; } = "";
    [ObservableProperty] public partial string Cvc { get; set; } = "•••";
    [ObservableProperty] public partial string Status { get; set; } = "";
    [ObservableProperty] public partial double Frost { get; set; }
    [ObservableProperty] public partial string FreezeLabel { get; set; } = "";
    [ObservableProperty] public partial string DetailsLabel { get; set; } = "";
    [ObservableProperty] public partial string LimitNote { get; set; } = "";
    [ObservableProperty] public partial bool OverLimit { get; set; }

    partial void OnFrozenChanged(bool value)
    {
        State.Frozen = value;
        Save();
    }

    partial void OnContactlessChanged(bool value)
    {
        State.Contactless = value;
        Save();
    }

    partial void OnOnlineChanged(bool value)
    {
        State.Online = value;
        Save();
    }

    partial void OnLimitChanged(double value)
    {
        var rounded = (decimal)Math.Round(value / 50) * 50;
        LimitAmount = rounded;
        if (rounded == State.Limit) return;
        State.Limit = rounded;
        Save();
    }

    partial void OnShowDetailsChanged(bool value) => Sync();

    private void Save()
    {
        if (_loading) return;
        Sync();
        _ledger.SaveCards();
    }

    public void Sync()
    {
        Spent = _ledger.CardSpentThisMonth(State.Id);
        Remaining = Math.Max(0, State.Limit - Spent);
        Used = State.Limit <= 0 ? 1 : Math.Clamp((double)(Spent / State.Limit), 0, 1);
        OverLimit = Spent > State.Limit;
        Frost = Frozen ? 1 : 0;
        Status = Frozen ? "FROZEN" : "ACTIVE";
        FreezeLabel = Frozen ? "UNFREEZE CARD" : "FREEZE CARD";
        DetailsLabel = ShowDetails ? "HIDE DETAILS" : "SHOW DETAILS";
        var bin = State.Id == "credit" ? "5412 7503 1186 " : State.Id == "virtual" ? "4026 9110 5540 " : "4026 9108 2273 ";
        Number = ShowDetails ? bin + State.Last4 : "••••  ••••  ••••  " + State.Last4;
        Cvc = ShowDetails ? (State.Id == "credit" ? "481" : State.Id == "virtual" ? "907" : "326") : "•••";
        LimitNote = Frozen ? "Payments are declined while the card is frozen."
            : OverLimit ? "This month is already over the new limit. Further payments are declined."
            : "Resets on the 1st of each month.";
    }
}

public partial class CardsViewModel : ViewModelBase
{
    private readonly Ledger _ledger;

    public CardsViewModel(Ledger ledger)
    {
        _ledger = ledger;
        Cards = ledger.Cards.Select(c => new CardVm(c, ledger)).ToList();
        ledger.Changed += Refresh;
        Selected = Cards[0];
        Refresh();
    }

    public List<CardVm> Cards { get; }

    [ObservableProperty] public partial CardVm? Selected { get; set; }
    [ObservableProperty] public partial List<TxnRowVm> Activity { get; set; } = new();
    [ObservableProperty] public partial bool NoActivity { get; set; }
    [ObservableProperty] public partial string ActivityTitle { get; set; } = "";

    partial void OnSelectedChanged(CardVm? value)
    {
        foreach (var c in Cards) c.IsSelected = c == value;
        Refresh();
    }

    [RelayCommand] private void Pick(CardVm card) => Selected = card;

    [RelayCommand]
    private void ToggleFreeze()
    {
        if (Selected is not null) Selected.Frozen = !Selected.Frozen;
    }

    [RelayCommand]
    private void ToggleDetails()
    {
        if (Selected is not null) Selected.ShowDetails = !Selected.ShowDetails;
    }

    private void Refresh()
    {
        foreach (var c in Cards) c.Sync();
        if (Selected is null) return;
        var id = Selected.State.Id;
        Activity = Lists.Rows(_ledger.Txns.Where(t => t.CardId == id), _ledger, 9);
        NoActivity = Activity.Count == 0;
        ActivityTitle = "RECENT ON ••" + Selected.Last4;
    }
}
