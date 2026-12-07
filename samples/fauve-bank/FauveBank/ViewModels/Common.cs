using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using FauveBank.Controls;
using FauveBank.Models;
using FauveBank.Services;

namespace FauveBank.ViewModels;

// Chart data. The charts read these properties by name, so each constructor pins its own
// public properties against trimming in the published browser build.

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

public sealed class SliceDatum
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(SliceDatum))]
    public SliceDatum(string label, double value, IBrush brush)
    {
        Label = label;
        Value = value;
        Brush = brush;
    }

    public string Label { get; }
    public double Value { get; }
    public IBrush Brush { get; }
}

public sealed class DayDatum
{
    [DynamicDependency(DynamicallyAccessedMemberTypes.PublicProperties, typeof(DayDatum))]
    public DayDatum(DateTime date, double value)
    {
        Date = date;
        Value = value;
    }

    public DateTime Date { get; }
    public double Value { get; }
}

/// <summary>A toggle used for filters, ranges and single-choice selectors.</summary>
public partial class ChipVm : ObservableObject
{
    private readonly Action<ChipVm>? _changed;

    public ChipVm(string id, string label, bool isOn = false, Action<ChipVm>? changed = null, string? color = null)
    {
        Id = id;
        Label = label;
        IsOn = isOn;
        Tint = Ink.B(color ?? "#2B0F3A");
        _changed = changed;
    }

    public string Id { get; }
    public string Label { get; }
    public IBrush Tint { get; }

    [ObservableProperty]
    public partial bool IsOn { get; set; }

    partial void OnIsOnChanged(bool value) => _changed?.Invoke(this);
}

public sealed class TxnRowVm
{
    public TxnRowVm(Txn txn, Ledger ledger)
    {
        Txn = txn;
        var cat = Categories.Get(txn.CategoryId);
        Title = txn.Title;
        Amount = txn.Amount;
        IsIn = txn.Amount > 0;
        LogoKey = txn.MerchantId;
        CategoryId = txn.CategoryId;
        CategoryName = Money.Upper(cat.Name);
        AccountName = Money.Upper(ledger.Account(txn.AccountId).Name);
        Time = Money.Time(txn.When);
        DateText = Money.Upper(Money.DayShort(txn.When));
        var method = txn.Method.Split('·')[0].Trim();
        Sub = string.IsNullOrEmpty(txn.Location) || txn.Location == "Fauve" ? method : $"{method} · {txn.Location}";
        Reference = txn.Reference ?? "";
        HasNote = !string.IsNullOrEmpty(txn.Note);
    }

    public Txn Txn { get; }
    public string Title { get; }
    public string Sub { get; }
    public string Reference { get; }
    public decimal Amount { get; }
    public bool IsIn { get; }
    public string LogoKey { get; }
    public string CategoryId { get; }
    public string CategoryName { get; }
    public string AccountName { get; }
    public string Time { get; }
    public string DateText { get; }
    public bool HasNote { get; }
}

public sealed class DateHeaderVm
{
    public DateHeaderVm(DateTime date, decimal net, int count, DateTime today)
    {
        Day = date.Day.ToString("00");
        Month = Money.Upper(date.ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture));
        Weekday = date == today ? "TODAY" : date == today.AddDays(-1) ? "YESTERDAY" : Money.Upper(date.DayOfWeek.ToString());
        Net = net;
        Count = count == 1 ? "1 ITEM" : count + " ITEMS";
    }

    public string Day { get; }
    public string Month { get; }
    public string Weekday { get; }
    public decimal Net { get; }
    public string Count { get; }
}

public sealed class StatVm
{
    public StatVm(string label, decimal amount, string caption = "", bool sign = false)
    {
        Label = label;
        Amount = amount;
        Caption = caption;
        IsMoney = true;
        ShowSign = sign;
        Text = "";
    }

    public StatVm(string label, string text, string caption = "")
    {
        Label = label;
        Text = text;
        Caption = caption;
    }

    public string Label { get; }
    public decimal Amount { get; }
    public string Text { get; }
    public string Caption { get; }
    public bool IsMoney { get; }
    public bool IsText => !IsMoney;
    public bool ShowSign { get; }
}

public sealed class NavItem
{
    public NavItem(string key, string number, string title)
    {
        Key = key;
        Number = number;
        Title = title;
    }

    public string Key { get; }
    public string Number { get; }
    public string Title { get; }
}

public static class Lists
{
    public static List<TxnRowVm> Rows(IEnumerable<Txn> txns, Ledger ledger, int take)
    {
        var list = new List<TxnRowVm>();
        foreach (var t in txns)
        {
            list.Add(new TxnRowVm(t, ledger));
            if (list.Count >= take) break;
        }
        return list;
    }
}
