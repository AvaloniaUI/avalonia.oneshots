using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace FauveBank.Models;

public enum AccountKind { Current, Savings, Credit }

public sealed class Account
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Tagline { get; init; } = "";
    public AccountKind Kind { get; init; }
    public string Iban { get; init; } = "";
    public string Last4 { get; init; } = "";
    public int Style { get; init; }
    public decimal Opening { get; init; }
    public decimal CreditLimit { get; init; }
    public decimal Rate { get; init; }
    public string Accent { get; init; } = "#6A2BFF";

    public string KindLabel => Kind switch
    {
        AccountKind.Current => "CURRENT",
        AccountKind.Savings => "SAVINGS",
        _ => "CREDIT"
    };
}

public sealed class Txn
{
    public string Id { get; set; } = "";
    public DateTime When { get; set; }
    public string AccountId { get; set; } = "";
    public decimal Amount { get; set; }
    public string MerchantId { get; set; } = "";
    public string Title { get; set; } = "";
    public string CategoryId { get; set; } = "";
    public string Method { get; set; } = "";
    public string Location { get; set; } = "";
    public string? Reference { get; set; }
    public string? Note { get; set; }
    public string? CardId { get; set; }
    public string? Fx { get; set; }
    public string? CounterId { get; set; }
    public bool IsUser { get; set; }
}

public sealed class Category
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Color { get; init; } = "#2B0F3A";
    public bool IsSpend { get; init; } = true;
}

public static class Categories
{
    public static readonly Category[] All =
    {
        new() { Id = "groceries", Name = "Groceries", Color = "#C6F432" },
        new() { Id = "dining", Name = "Eating out", Color = "#FF6A4D" },
        new() { Id = "home", Name = "Home & bills", Color = "#6A2BFF" },
        new() { Id = "travel", Name = "Travel", Color = "#2B0F3A" },
        new() { Id = "shopping", Name = "Shopping", Color = "#B79CFF" },
        new() { Id = "transport", Name = "Transport", Color = "#FFB21F" },
        new() { Id = "subscriptions", Name = "Subscriptions", Color = "#FF8FD6" },
        new() { Id = "health", Name = "Health", Color = "#17A77B" },
        new() { Id = "entertainment", Name = "Culture & nights", Color = "#8E1F6B" },
        new() { Id = "payments", Name = "People", Color = "#8F84A6" },
        new() { Id = "income", Name = "Income", Color = "#C6F432", IsSpend = false },
        new() { Id = "transfer", Name = "Transfer", Color = "#B8AED0", IsSpend = false },
    };

    private static readonly Dictionary<string, Category> Map = Build();

    private static Dictionary<string, Category> Build()
    {
        var d = new Dictionary<string, Category>();
        foreach (var c in All) d[c.Id] = c;
        return d;
    }

    public static Category Get(string id) => Map.TryGetValue(id, out var c) ? c : All[^1];

    public static IEnumerable<Category> Spending()
    {
        foreach (var c in All)
            if (c.IsSpend) yield return c;
    }
}

public sealed class Merchant
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string CategoryId { get; init; } = "";
    public string Place { get; init; } = "";
    public string Country { get; init; } = "DE";
    public int Mark { get; init; }
    public string ColorA { get; init; } = "#2B0F3A";
    public string ColorB { get; init; } = "#C6F432";
    public string Blurb { get; init; } = "";
    public bool Online { get; init; }
}

public enum GoalKind { Travel, Home, Emergency, Purchase }

public sealed class Goal
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public GoalKind Kind { get; set; }
    public decimal Target { get; set; }
    public decimal Saved { get; set; }
    public decimal Monthly { get; set; }
    public string AccountId { get; set; } = "reserve";
}

public sealed class CardState
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string Form { get; set; } = "PHYSICAL";
    public string AccountId { get; set; } = "";
    public string Last4 { get; set; } = "";
    public string Expiry { get; set; } = "";
    public int Style { get; set; }
    public bool Frozen { get; set; }
    public bool Contactless { get; set; } = true;
    public bool Online { get; set; } = true;
    public decimal Limit { get; set; }
    public decimal LimitMax { get; set; }
}

public sealed class Recipient
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Iban { get; init; } = "";
    public string Bank { get; init; } = "";
    public string Tint { get; init; } = "#6A2BFF";
    public string Kind { get; init; } = "PERSON";

    public string Initials
    {
        get
        {
            var parts = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? $"{parts[0][0]}{parts[^1][0]}" : Name[..Math.Min(2, Name.Length)].ToUpperInvariant();
        }
    }
}

public enum RuleKind { Bill, Subscription, Salary, Saving, Funding }

public sealed class Rule
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string MerchantId { get; init; } = "";
    public string AccountId { get; init; } = "";
    public string? CounterId { get; init; }
    public decimal Amount { get; init; }
    public int Day { get; init; }
    public bool ShiftWeekend { get; init; }
    public string CategoryId { get; init; } = "";
    public string Method { get; init; } = "";
    public RuleKind Kind { get; init; }
    public DateTime Start { get; init; } = new(2025, 1, 1);

    public DateTime DateFor(int year, int month)
    {
        var day = Math.Min(Day, DateTime.DaysInMonth(year, month));
        var d = new DateTime(year, month, day);
        if (ShiftWeekend)
        {
            if (d.DayOfWeek == DayOfWeek.Saturday) d = d.AddDays(-1);
            else if (d.DayOfWeek == DayOfWeek.Sunday) d = d.AddDays(-2);
        }
        return d;
    }
}

public sealed class Scheduled
{
    public string Id { get; set; } = "";
    public string FromId { get; set; } = "";
    public string? ToAccountId { get; set; }
    public string? RecipientId { get; set; }
    public decimal Amount { get; set; }
    public string Reference { get; set; } = "";
    public DateTime Date { get; set; }
}

public sealed class LedgerEvent
{
    public DateTime Date { get; init; }
    public string Title { get; init; } = "";
    public decimal Amount { get; init; }
    public string AccountId { get; init; } = "";
    public int Weight { get; init; }
}

public sealed class PersistedState
{
    public int Version { get; set; } = 1;
    public int Seq { get; set; }
    public bool Private { get; set; }
    public List<Txn> UserTxns { get; set; } = new();
    public Dictionary<string, string> CategoryEdits { get; set; } = new();
    public Dictionary<string, string> Notes { get; set; } = new();
    public List<Goal>? Goals { get; set; }
    public List<CardState>? Cards { get; set; }
    public List<Scheduled> Scheduled { get; set; } = new();
}

[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(PersistedState))]
public partial class StateJson : JsonSerializerContext
{
}
