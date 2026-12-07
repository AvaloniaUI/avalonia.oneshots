using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FauveBank.Models;

namespace FauveBank.Services;

public sealed partial class Ledger
{
    private static readonly string[] Groceries = { "marche", "kornblum", "nordmarkt", "nordmarkt", "spaeti", "marche" };
    private static readonly string[] Coffee = { "tacet", "bruehwerk", "tacet" };
    private static readonly string[] Dining = { "lume", "koto", "pale", "sahar", "sahar", "koto" };
    private static readonly string[] Transport = { "velo", "velo", "taxilin", "bahn" };
    private static readonly string[] Shopping = { "mono", "hausform", "nachtbuch", "nachtbuch", "kabel" };
    private static readonly string[] Fun = { "arsenal", "sonar", "insel", "arsenal" };
    private static readonly string[] FriendRefs = { "Dinner split", "Concert tickets", "Birthday gift", "Brunch", "Weekend groceries", "Taxi home", "Flat-warming present" };
    private static readonly string[] FriendIds = { "jonas", "mira", "lukas", "sofia", "aiko", "emre", "clara" };

    private List<Txn> Generate()
    {
        var list = new List<Txn>(3200);
        var bal = new Dictionary<string, decimal>();
        foreach (var a in Accounts) bal[a.Id] = a.Opening;
        var oneOffs = SeedData.OneOffs.ToLookup(o => o.Date);

        for (var d = Anchor; d <= Today; d = d.AddDays(1))
        {
            var day = d;
            var rng = new Rng((day - new DateTime(2020, 1, 1)).Days);
            var n = 0;
            var weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var trip = SeedData.Trips.FirstOrDefault(t => day >= t.Start && day <= t.End);

            Txn? Add(string acct, decimal amount, string merchantId, string title, string cat, string method, string location,
                int hour, int minute, string? card = null, string? fx = null, string? counter = null, string? reference = null)
            {
                var when = day.AddHours(hour).AddMinutes(minute);
                n++;
                if (when > Now) return null;
                var t = new Txn
                {
                    Id = "g" + day.ToString("yyMMdd", CultureInfo.InvariantCulture) + "-" + n, When = when, AccountId = acct, Amount = amount, MerchantId = merchantId, Title = title,
                    CategoryId = cat, Method = method, Location = location, CardId = card, Fx = fx, CounterId = counter, Reference = reference
                };
                list.Add(t);
                bal[acct] += amount;
                return t;
            }

            void Move(string from, string to, decimal amount, string reference, string method, int hour)
            {
                if (amount <= 0) return;
                if (Add(from, -amount, "acct:" + to, "To " + Account(to).Name, "transfer", method, "Fauve", hour, 0, counter: to, reference: reference) is null) return;
                Add(to, amount, "acct:" + from, "From " + Account(from).Name, "transfer", method, "Fauve", hour, 0, counter: from, reference: reference);
            }

            void Buy(string merchantId, decimal amount, int hour, int minute, bool forceCredit = false, string? fx = null, string? reference = null)
            {
                var m = _merchantMap[merchantId];
                string acct, card, method;
                if (forceCredit)
                {
                    acct = "credit"; card = "credit";
                    method = m.Online ? "Credit ••7730 · Online" : "Credit ••7730 · Chip & PIN";
                }
                else if (m.Online)
                {
                    acct = "everyday"; card = "virtual"; method = "Virtual ••9025 · Online";
                }
                else
                {
                    acct = "everyday"; card = "debit";
                    method = amount < 50 ? "Debit ••4417 · Contactless" : "Debit ••4417 · Chip & PIN";
                }

                if (acct == "everyday" && bal[acct] - amount < 250) return;
                Add(acct, -amount, merchantId, m.Name, m.CategoryId, method, m.Place, hour, minute, card, fx, reference: reference);
            }

            // 1 · standing rules (salary, bills, subscriptions, savings)
            foreach (var r in Rules)
            {
                if (r.Start > day || r.DateFor(day.Year, day.Month) != day) continue;
                var amount = RuleAmount(r, day);
                if (r.CounterId is not null)
                {
                    var move = -amount;
                    if (r.Kind == RuleKind.Saving && bal[r.AccountId] - move < 400)
                        move = Math.Max(0, Math.Floor((bal[r.AccountId] - 400) / 50) * 50);
                    Move(r.AccountId, r.CounterId, move, r.Title, r.Method, 5);
                }
                else
                {
                    var m = _merchantMap[r.MerchantId];
                    var card = r.AccountId == "credit" ? "credit" : null;
                    Add(r.AccountId, amount, r.MerchantId, m.Name, r.CategoryId, r.Method, m.Place, r.Kind == RuleKind.Salary ? 7 : 6, 10 + n, card, reference: r.Title);
                }
            }

            // 2 · the credit card is cleared from Everyday on the 20th
            if (day.Day == 20 && bal["credit"] < 0)
            {
                var pay = Math.Min(-bal["credit"], Math.Max(0, bal["everyday"] - 300));
                Move("everyday", "credit", Math.Round(pay, 2), "Credit card repayment", "Direct debit", 6);
            }

            // 3 · one-off events
            foreach (var o in oneOffs[day])
            {
                var m = _merchantMap[o.MerchantId];
                var method = o.Amount > 0 ? "SEPA credit"
                    : o.CardId == "credit" ? (m.Online ? "Credit ••7730 · Online" : "Credit ••7730 · Chip & PIN")
                    : "Debit ••4417 · Chip & PIN";
                Add(o.AccountId, o.Amount, o.MerchantId, m.Name, o.CategoryId, method, m.Place, 11, 24, o.CardId, o.Fx, reference: o.Reference);
            }

            // 4 · everyday life, either away or at home
            if (trip is not null)
            {
                var count = 3 + rng.Int(3);
                for (var i = 0; i < count; i++)
                {
                    var id = rng.Pick(trip.MerchantIds);
                    var local = rng.Amount(trip.Lo, trip.Hi, 1.4);
                    if (trip.Rate > 20) local = Math.Round(local / 10) * 10;
                    var eur = Math.Round(local / trip.Rate, 2);
                    var fx = trip.Rate == 1m ? null
                        : $"{trip.Symbol} {local.ToString(trip.Rate > 20 ? "#,##0" : "#,##0.00", CultureInfo.InvariantCulture)} · rate {trip.Rate.ToString("0.00", CultureInfo.InvariantCulture)}";
                    Buy(id, eur, 8 + i * 3 + rng.Int(2), rng.Int(60), true, fx);
                }
            }
            else
            {
                if (rng.Chance(weekend ? 0.55 : 0.4)) Buy(rng.Pick(Groceries), rng.Amount(9, 78, 1.3), 17 + rng.Int(3), rng.Int(60));
                if (rng.Chance(weekend ? 0.3 : 0.55)) Buy(rng.Pick(Coffee), Math.Round(rng.Amount(3.2, 6.4, 1) * 10) / 10, 8 + rng.Int(2), rng.Int(60));
                if (rng.Chance(day.DayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday ? 0.58 : 0.24)) Buy(rng.Pick(Dining), rng.Amount(11, 74, 1.5), 19 + rng.Int(3), rng.Int(60));
                if (rng.Chance(0.2)) Buy(rng.Pick(Transport), rng.Amount(2.9, 31, 2.2), 7 + rng.Int(14), rng.Int(60));
                if (rng.Chance(0.085))
                {
                    var id = rng.Pick(Shopping);
                    Buy(id, rng.Amount(16, 190, 1.9), 12 + rng.Int(6), rng.Int(60), id == "kabel");
                }
                if (rng.Chance(0.045)) Buy("linde", rng.Amount(5, 42, 1.6), 10 + rng.Int(8), rng.Int(60));
                if (rng.Chance(weekend ? 0.24 : 0.06)) Buy(rng.Pick(Fun), rng.Amount(9, 48, 1.4), 20 + rng.Int(3), rng.Int(60));

                if (rng.Chance(0.1) && bal["household"] > 160)
                    Add("household", -rng.Amount(18, 72, 1.3), "nordmarkt", "Nordmarkt", "groceries", "Debit ••6120 · Chip & PIN", "Mitte, Berlin", 18, rng.Int(60), reference: "Household shop");
            }

            // 5 · people and the odd invoice
            if (rng.Chance(0.07))
            {
                var r = Recipient(rng.Pick(FriendIds))!;
                var amount = rng.Amount(12, 86, 1.4);
                if (rng.Chance(0.3))
                    Add("everyday", amount, "rcp:" + r.Id, r.Name, "income", "SEPA Instant", r.Bank, 13, rng.Int(60), reference: rng.Pick(FriendRefs));
                else if (bal["everyday"] - amount > 250)
                    Add("everyday", -amount, "rcp:" + r.Id, r.Name, "payments", "SEPA Instant", r.Bank, 21, rng.Int(60), reference: rng.Pick(FriendRefs));
            }

            if (rng.Chance(1 / 62.0))
                Add("everyday", Math.Round(rng.Amount(480, 1250, 1) / 10) * 10, "halm", "Studio Halm", "income", "SEPA credit", "Leipzig", 9, 40,
                    reference: "Invoice " + day.ToString("yyMM", CultureInfo.InvariantCulture) + "-" + (10 + rng.Int(80)));

            // 6 · interest lands on the last day of the month
            if (day.Day == DateTime.DaysInMonth(day.Year, day.Month))
            {
                foreach (var a in Accounts)
                {
                    if (a.Kind != AccountKind.Savings) continue;
                    var interest = Math.Round(bal[a.Id] * a.Rate / 12m, 2);
                    if (interest > 0) Add(a.Id, interest, "fauve", "Interest", "income", "Interest credit", "Fauve", 23, 50, reference: (a.Rate * 100).ToString("0.00", CultureInfo.InvariantCulture) + "% AER");
                }
            }
        }

        return list;
    }
}
