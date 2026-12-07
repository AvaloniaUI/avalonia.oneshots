using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FauveBank.Models;

namespace FauveBank.Services;

/// <summary>
/// The single financial model behind every screen. History is generated per day from a fixed
/// anchor with a day-seeded generator, so it is identical on every launch; whatever the user
/// does (transfers, edits, goals, card settings) is stored as a delta on top of it.
/// </summary>
public sealed partial class Ledger
{
    public static readonly DateTime Anchor = new(2025, 10, 1);

    private readonly IStateStore _store;
    private readonly Dictionary<string, Account> _accountMap = new();
    private readonly Dictionary<string, Merchant> _merchantMap = new();
    private readonly Dictionary<string, decimal> _balances = new();
    private readonly Dictionary<string, decimal[]> _dailyCache = new();
    private readonly Dictionary<string, string> _categoryEdits = new();
    private readonly Dictionary<string, string> _notes = new();
    private readonly List<Txn> _userTxns = new();
    private int _seq;

    public DateTime Now { get; }
    public DateTime Today => Now.Date;
    public int DayCount => (Today - Anchor).Days + 1;

    public IReadOnlyList<Account> Accounts { get; }
    public IReadOnlyList<Merchant> Merchants { get; }
    public IReadOnlyList<Recipient> Recipients { get; }
    public IReadOnlyList<Rule> Rules { get; }
    public List<Txn> Txns { get; private set; } = new();
    public List<Goal> Goals { get; private set; } = new();
    public List<CardState> Cards { get; private set; } = new();
    public List<Scheduled> ScheduledPayments { get; private set; } = new();
    public List<LedgerEvent> Events { get; private set; } = new();
    public bool PrivateMode { get; private set; }

    public event Action? Changed;

    public Ledger(IStateStore store, DateTime now)
    {
        _store = store;
        Now = now;
        Accounts = SeedData.Accounts;
        Merchants = SeedData.Merchants;
        Recipients = SeedData.Recipients;
        Rules = SeedData.Rules;
        foreach (var a in Accounts) _accountMap[a.Id] = a;
        foreach (var m in Merchants) _merchantMap[m.Id] = m;

        var generated = Generate();
        LoadState();
        Txns = generated;
        Txns.AddRange(_userTxns);
        ApplyEdits();
        Recompute();
        EnsureDefaults();
        if (RunScheduled()) Recompute();
    }

    // ---------------------------------------------------------------- lookups

    public Account Account(string id) => _accountMap[id];
    public bool IsAccount(string id) => _accountMap.ContainsKey(id);

    public Merchant? Merchant(string id) => _merchantMap.TryGetValue(id, out var m) ? m : null;

    public Recipient? Recipient(string id) => Recipients.FirstOrDefault(r => r.Id == id);

    public decimal Balance(string accountId) => _balances.TryGetValue(accountId, out var b) ? b : 0m;

    public decimal TotalAvailable => Accounts.Where(a => a.Kind != AccountKind.Credit).Sum(a => Balance(a.Id));

    public decimal CreditUsed => Accounts.Where(a => a.Kind == AccountKind.Credit).Sum(a => Math.Max(0, -Balance(a.Id)));

    /// <summary>What can leave an account right now: savings keep their goal pots earmarked.</summary>
    public decimal Spendable(string accountId)
    {
        var a = Account(accountId);
        return a.Kind switch
        {
            AccountKind.Credit => 0m,
            AccountKind.Savings => Math.Max(0, Unallocated(accountId)),
            _ => Math.Max(0, Balance(accountId))
        };
    }

    public decimal Unallocated(string accountId) =>
        Balance(accountId) - Goals.Where(g => g.AccountId == accountId).Sum(g => g.Saved);

    /// <summary>End-of-day balances from the anchor to today. A null id means everything that is available (current + savings).</summary>
    public decimal[] Daily(string? accountId)
    {
        var key = accountId ?? "*";
        if (_dailyCache.TryGetValue(key, out var cached)) return cached;

        var n = DayCount;
        var delta = new decimal[n];
        decimal opening = 0;
        foreach (var a in Accounts)
        {
            if (accountId is null ? a.Kind == AccountKind.Credit : a.Id != accountId) continue;
            opening += a.Opening;
        }

        foreach (var t in Txns)
        {
            if (accountId is null)
            {
                if (Account(t.AccountId).Kind == AccountKind.Credit) continue;
            }
            else if (t.AccountId != accountId) continue;

            var i = (t.When.Date - Anchor).Days;
            if (i >= 0 && i < n) delta[i] += t.Amount;
        }

        var result = new decimal[n];
        var run = opening;
        for (var i = 0; i < n; i++)
        {
            run += delta[i];
            result[i] = run;
        }

        _dailyCache[key] = result;
        return result;
    }

    public IEnumerable<Txn> Spending(DateTime from, DateTime toExclusive) =>
        Txns.Where(t => t.Amount < 0 && t.When >= from && t.When < toExclusive && Categories.Get(t.CategoryId).IsSpend);

    public decimal Income(DateTime from, DateTime toExclusive) =>
        Txns.Where(t => t.Amount > 0 && t.CategoryId == "income" && t.When >= from && t.When < toExclusive).Sum(t => t.Amount);

    /// <summary>Net money moved from current accounts into savings.</summary>
    public decimal Saved(DateTime from, DateTime toExclusive) =>
        Txns.Where(t => t.CategoryId == "transfer" && t.When >= from && t.When < toExclusive
                        && Account(t.AccountId).Kind == AccountKind.Savings
                        && t.CounterId is not null && IsAccount(t.CounterId)
                        && Account(t.CounterId).Kind != AccountKind.Savings)
            .Sum(t => t.Amount);

    public decimal CardSpentThisMonth(string cardId)
    {
        var start = new DateTime(Today.Year, Today.Month, 1);
        return -Txns.Where(t => t.CardId == cardId && t.Amount < 0 && t.When >= start).Sum(t => t.Amount);
    }

    public static decimal RuleAmount(Rule rule, DateTime date)
    {
        if (rule.Id != "energy") return rule.Amount;
        // Heating season costs more; the same curve drives history and projection.
        var season = date.Month is 11 or 12 or 1 or 2 ? 1.32m : date.Month is 3 or 10 ? 1.12m : date.Month is 6 or 7 or 8 ? 0.82m : 1m;
        return Math.Round(rule.Amount * season, 2);
    }

    /// <summary>Recurring commitments that fall inside a future window.</summary>
    public IEnumerable<(DateTime Date, Rule Rule, decimal Amount)> Upcoming(DateTime fromExclusive, int days)
    {
        var end = fromExclusive.AddDays(days);
        var month = new DateTime(fromExclusive.Year, fromExclusive.Month, 1);
        while (month <= end)
        {
            foreach (var r in Rules)
            {
                var d = r.DateFor(month.Year, month.Month);
                if (d > fromExclusive && d <= end && r.Start <= d) yield return (d, r, RuleAmount(r, d));
            }
            month = month.AddMonths(1);
        }
    }

    // ---------------------------------------------------------------- mutations

    public void SetPrivate(bool value)
    {
        if (PrivateMode == value) return;
        PrivateMode = value;
        Privacy.Hidden = value;
        Persist();
    }

    public string? Transfer(string fromId, string toId, decimal amount, string reference)
    {
        amount = Math.Round(amount, 2);
        if (amount <= 0) return "Enter an amount.";
        if (fromId == toId) return "Choose two different accounts.";
        if (amount > Spendable(fromId)) return $"{Account(fromId).Name} only has {Money.Format(Spendable(fromId))} available.";

        AddTransferPair(fromId, toId, amount, reference, Now, true);
        Commit();
        return null;
    }

    public string? Pay(string fromId, Recipient recipient, decimal amount, string reference)
    {
        amount = Math.Round(amount, 2);
        if (amount <= 0) return "Enter an amount.";
        if (amount > Spendable(fromId)) return $"{Account(fromId).Name} only has {Money.Format(Spendable(fromId))} available.";

        AddPayment(fromId, recipient, amount, reference, Now);
        Commit();
        return null;
    }

    public string? Schedule(string fromId, string? toAccountId, string? recipientId, decimal amount, string reference, DateTime date)
    {
        amount = Math.Round(amount, 2);
        if (amount <= 0) return "Enter an amount.";
        if (toAccountId is not null && toAccountId == fromId) return "Choose two different accounts.";
        ScheduledPayments.Add(new Scheduled
        {
            Id = "s" + (++_seq),
            FromId = fromId,
            ToAccountId = toAccountId,
            RecipientId = recipientId,
            Amount = amount,
            Reference = reference,
            Date = date.Date
        });
        ScheduledPayments = ScheduledPayments.OrderBy(s => s.Date).ToList();
        Commit();
        return null;
    }

    public void CancelScheduled(string id)
    {
        ScheduledPayments.RemoveAll(s => s.Id == id);
        Commit();
    }

    public void SetCategory(Txn txn, string categoryId)
    {
        if (txn.CategoryId == categoryId) return;
        txn.CategoryId = categoryId;
        if (!txn.IsUser) _categoryEdits[txn.Id] = categoryId;
        Commit();
    }

    public void SetNote(Txn txn, string? note)
    {
        note = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (txn.Note == note) return;
        txn.Note = note;
        if (!txn.IsUser)
        {
            if (note is null) _notes.Remove(txn.Id);
            else _notes[txn.Id] = note;
        }
        Persist();
    }

    public string? AllocateToGoal(Goal goal, decimal amount, string sourceId)
    {
        amount = Math.Round(amount, 2);
        if (amount <= 0) return "Choose an amount.";
        if (sourceId == goal.AccountId)
        {
            if (amount > Unallocated(goal.AccountId))
                return $"Only {Money.Format(Math.Max(0, Unallocated(goal.AccountId)))} is unallocated in {Account(goal.AccountId).Name}.";
        }
        else
        {
            if (amount > Spendable(sourceId)) return $"{Account(sourceId).Name} only has {Money.Format(Spendable(sourceId))} available.";
            AddTransferPair(sourceId, goal.AccountId, amount, "Goal · " + goal.Name, Now, true);
        }

        goal.Saved += amount;
        Commit();
        return null;
    }

    public Goal CreateGoal(string name, GoalKind kind, decimal target, decimal monthly)
    {
        var g = new Goal
        {
            Id = "goal" + (++_seq),
            Name = name,
            Kind = kind,
            Target = Math.Max(50, target),
            Monthly = monthly,
            AccountId = "reserve"
        };
        Goals.Add(g);
        Commit();
        return g;
    }

    public void SetGoalMonthly(Goal goal, decimal monthly)
    {
        goal.Monthly = monthly;
        Commit();
    }

    /// <summary>Card settings touch nothing else in the model, so they only need storing.</summary>
    public void SaveCards() => Persist();

    // ---------------------------------------------------------------- internals

    private void AddTransferPair(string fromId, string toId, decimal amount, string reference, DateTime when, bool user)
    {
        var from = Account(fromId);
        var to = Account(toId);
        var a = new Txn
        {
            Id = "u" + (++_seq), When = when, AccountId = fromId, Amount = -amount, MerchantId = "acct:" + toId,
            Title = "To " + to.Name, CategoryId = "transfer", Method = "Instant transfer", Location = "Fauve",
            Reference = reference, CounterId = toId, IsUser = user
        };
        var b = new Txn
        {
            Id = "u" + (++_seq), When = when, AccountId = toId, Amount = amount, MerchantId = "acct:" + fromId,
            Title = "From " + from.Name, CategoryId = "transfer", Method = "Instant transfer", Location = "Fauve",
            Reference = reference, CounterId = fromId, IsUser = user
        };
        _userTxns.Add(a);
        _userTxns.Add(b);
        Txns.Add(a);
        Txns.Add(b);
    }

    private void AddPayment(string fromId, Recipient recipient, decimal amount, string reference, DateTime when)
    {
        var t = new Txn
        {
            Id = "u" + (++_seq), When = when, AccountId = fromId, Amount = -amount, MerchantId = "rcp:" + recipient.Id,
            Title = recipient.Name, CategoryId = "payments", Method = "SEPA Instant", Location = recipient.Bank,
            Reference = reference, IsUser = true
        };
        _userTxns.Add(t);
        Txns.Add(t);
    }

    private bool RunScheduled()
    {
        var due = ScheduledPayments.Where(s => s.Date <= Today).ToList();
        if (due.Count == 0) return false;
        foreach (var s in due)
        {
            var when = s.Date.AddHours(6);
            if (s.ToAccountId is not null && IsAccount(s.ToAccountId))
                AddTransferPair(s.FromId, s.ToAccountId, s.Amount, s.Reference, when, true);
            else if (s.RecipientId is not null && Recipient(s.RecipientId) is { } r)
                AddPayment(s.FromId, r, s.Amount, s.Reference, when);
            ScheduledPayments.Remove(s);
        }
        Persist();
        return true;
    }

    private void Commit()
    {
        Recompute();
        Persist();
        Changed?.Invoke();
    }

    private void Recompute()
    {
        Txns.Sort((x, y) =>
        {
            var c = y.When.CompareTo(x.When);
            return c != 0 ? c : string.CompareOrdinal(y.Id, x.Id);
        });
        _balances.Clear();
        foreach (var a in Accounts) _balances[a.Id] = a.Opening;
        foreach (var t in Txns) _balances[t.AccountId] += t.Amount;
        _dailyCache.Clear();
        BuildEvents();
    }

    private void BuildEvents()
    {
        var list = new List<LedgerEvent>();
        foreach (var t in Txns)
        {
            if (t.CategoryId == "income" && t.MerchantId == "nordlys")
                list.Add(new LedgerEvent { Date = t.When.Date, Title = t.Reference ?? "Salary", Amount = t.Amount, AccountId = t.AccountId, Weight = t.Amount > 4500 ? 4 : 1 });
            else if (t.CategoryId == "income" && t.Amount >= 400)
                list.Add(new LedgerEvent { Date = t.When.Date, Title = t.Title, Amount = t.Amount, AccountId = t.AccountId, Weight = 2 });
            else if (t.Amount <= -450 && Categories.Get(t.CategoryId).IsSpend && t.CategoryId != "home")
                list.Add(new LedgerEvent { Date = t.When.Date, Title = t.Title, Amount = t.Amount, AccountId = t.AccountId, Weight = 3 });
            else if (t.IsUser && t.Amount <= -300)
                list.Add(new LedgerEvent { Date = t.When.Date, Title = t.Title, Amount = t.Amount, AccountId = t.AccountId, Weight = 3 });
        }

        foreach (var trip in SeedData.Trips)
        {
            if (trip.Start > Today) continue;
            var total = Txns.Where(t => t.CategoryId is "travel" or "dining" or "shopping" or "entertainment" or "transport"
                                        && t.When.Date >= trip.Start && t.When.Date <= trip.End && t.AccountId == "credit").Sum(t => t.Amount);
            list.Add(new LedgerEvent { Date = trip.Start, Title = "Trip to " + trip.City, Amount = total, AccountId = "credit", Weight = 5 });
        }

        Events = list.OrderBy(e => e.Date).ToList();
    }

    private void EnsureDefaults()
    {
        if (Goals.Count == 0) Goals = SeedData.DefaultGoals();
        if (Cards.Count == 0) Cards = SeedData.DefaultCards();

        // Goal pots can never hold more than the account they live in.
        foreach (var group in Goals.GroupBy(g => g.AccountId))
        {
            var balance = Balance(group.Key);
            var sum = group.Sum(g => g.Saved);
            if (sum <= balance || sum <= 0) continue;
            var k = Math.Max(0, balance) / sum;
            foreach (var g in group) g.Saved = Math.Floor(g.Saved * k);
        }
    }

    private void ApplyEdits()
    {
        if (_categoryEdits.Count == 0 && _notes.Count == 0) return;
        foreach (var t in Txns)
        {
            if (_categoryEdits.TryGetValue(t.Id, out var c)) t.CategoryId = c;
            if (_notes.TryGetValue(t.Id, out var n)) t.Note = n;
        }
    }

    private void LoadState()
    {
        try
        {
            var json = _store.Load();
            if (string.IsNullOrWhiteSpace(json)) return;
            var s = JsonSerializer.Deserialize(json, StateJson.Default.PersistedState);
            if (s is null) return;
            _seq = s.Seq;
            PrivateMode = s.Private;
            Privacy.Hidden = s.Private;
            _userTxns.AddRange(s.UserTxns.Where(t => IsAccount(t.AccountId)));
            foreach (var kv in s.CategoryEdits) _categoryEdits[kv.Key] = kv.Value;
            foreach (var kv in s.Notes) _notes[kv.Key] = kv.Value;
            if (s.Goals is { Count: > 0 }) Goals = s.Goals;
            if (s.Cards is { Count: > 0 }) Cards = s.Cards;
            ScheduledPayments = s.Scheduled.Where(x => IsAccount(x.FromId)).OrderBy(x => x.Date).ToList();
        }
        catch (Exception)
        {
            // A corrupt or outdated save falls back to the generated history.
        }
    }

    private void Persist()
    {
        try
        {
            var s = new PersistedState
            {
                Seq = _seq,
                Private = PrivateMode,
                UserTxns = _userTxns,
                CategoryEdits = _categoryEdits,
                Notes = _notes,
                Goals = Goals,
                Cards = Cards,
                Scheduled = ScheduledPayments
            };
            _store.Save(JsonSerializer.Serialize(s, StateJson.Default.PersistedState));
        }
        catch (Exception)
        {
            // Storage can be unavailable (private browsing); the session still works in memory.
        }
    }
}
