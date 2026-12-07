using System;
using System.Collections.Generic;
using FauveBank.Models;

namespace FauveBank.Services;

public sealed record Trip(DateTime Start, DateTime End, string City, string Symbol, decimal Rate, string[] MerchantIds, double Lo, double Hi);

public sealed record OneOff(DateTime Date, string AccountId, decimal Amount, string MerchantId, string CategoryId, string? CardId, string? Reference = null, string? Fx = null);

/// <summary>Everything fictional that the generator draws from.</summary>
public static class SeedData
{
    public const string Customer = "Ines Keller";

    public static readonly Account[] Accounts =
    {
        new() { Id = "everyday", Name = "Everyday", Tagline = "Daily spending", Kind = AccountKind.Current, Iban = "DE41 1005 0000 0240 4417 08", Last4 = "4417", Style = 0, Opening = 3640.20m, Accent = "#6A2BFF" },
        new() { Id = "household", Name = "Household", Tagline = "Rent and bills", Kind = AccountKind.Current, Iban = "DE07 1005 0000 0240 6120 55", Last4 = "6120", Style = 1, Opening = 742.10m, Accent = "#FF6A4D" },
        new() { Id = "reserve", Name = "Reserve", Tagline = "Goal pots · 2.10% AER", Kind = AccountKind.Savings, Iban = "DE66 1005 0000 0871 0033 19", Last4 = "3319", Style = 2, Opening = 12860.00m, Rate = 0.021m, Accent = "#C6F432" },
        new() { Id = "horizon", Name = "Horizon", Tagline = "90-day notice · 3.20% AER", Kind = AccountKind.Savings, Iban = "DE12 1005 0000 0871 0090 42", Last4 = "9042", Style = 3, Opening = 16500.00m, Rate = 0.032m, Accent = "#B79CFF" },
        new() { Id = "credit", Name = "Fauve Credit", Tagline = "Limit €6,000", Kind = AccountKind.Credit, Iban = "Card account 5412 ···· 7730", Last4 = "7730", Style = 4, Opening = -284.60m, CreditLimit = 6000m, Accent = "#2B0F3A" },
    };

    private static Merchant M(string id, string name, string cat, string place, int mark, string a, string b, string blurb, string country = "DE", bool online = false) =>
        new() { Id = id, Name = name, CategoryId = cat, Place = place, Country = country, Mark = mark, ColorA = a, ColorB = b, Blurb = blurb, Online = online };

    public static readonly Merchant[] Merchants =
    {
        // groceries
        M("marche", "Marché Vert", "groceries", "Kreuzberg, Berlin", 0, "#1E6B45", "#C6F432", "Neighbourhood greengrocer and deli"),
        M("kornblum", "Kornblum Bio", "groceries", "Neukölln, Berlin", 1, "#F2C230", "#2B0F3A", "Organic supermarket"),
        M("nordmarkt", "Nordmarkt", "groceries", "Mitte, Berlin", 2, "#2B0F3A", "#FF6A4D", "Full-range supermarket"),
        M("spaeti", "Späti 24", "groceries", "Kreuzberg, Berlin", 3, "#FF6A4D", "#FFF3D6", "Corner shop, open late"),
        // dining
        M("lume", "Osteria Lume", "dining", "Prenzlauer Berg, Berlin", 4, "#8E1F6B", "#FFD9EC", "Candle-lit pasta kitchen"),
        M("koto", "Ramen Koto", "dining", "Mitte, Berlin", 5, "#2B0F3A", "#FFB21F", "Twelve-seat noodle counter"),
        M("pale", "Bistro Pâle", "dining", "Charlottenburg, Berlin", 6, "#B79CFF", "#2B0F3A", "Natural wine and small plates"),
        M("sahar", "Falafel Sahar", "dining", "Neukölln, Berlin", 7, "#17A77B", "#F4F0DC", "Lunch counter"),
        M("tacet", "Café Tacet", "dining", "Kreuzberg, Berlin", 2, "#6A2BFF", "#E9E4F7", "Quiet espresso bar"),
        M("bruehwerk", "Brühwerk", "dining", "Mitte, Berlin", 0, "#3B2A20", "#E8C9A0", "Roastery and filter bar"),
        // transport
        M("velo", "Velo Share", "transport", "Berlin", 1, "#C6F432", "#2B0F3A", "City bike rental", online: true),
        M("taxilin", "Taxi Lin", "transport", "Berlin", 3, "#FFB21F", "#2B0F3A", "Electric cab cooperative"),
        M("bahn", "Bahn Regio", "transport", "Berlin Hbf", 5, "#D7263D", "#FFFFFF", "Regional and long-distance rail", online: true),
        M("atlas", "Atlas Pass", "transport", "Berlin", 6, "#2B0F3A", "#C6F432", "Monthly transit pass"),
        // shopping
        M("mono", "Atelier Mono", "shopping", "Mitte, Berlin", 4, "#111111", "#E9E4F7", "Clothing, mostly black"),
        M("hausform", "Haus & Form", "shopping", "Schöneberg, Berlin", 7, "#FF6A4D", "#2B0F3A", "Furniture and objects"),
        M("nachtbuch", "Nachtbuch", "shopping", "Friedrichshain, Berlin", 2, "#3D2B8F", "#F4F0DC", "Independent bookshop"),
        M("kabel", "Kabel & Co", "shopping", "Online", 5, "#6A2BFF", "#C6F432", "Electronics", online: true),
        M("radtat", "Rad & Tat", "shopping", "Kreuzberg, Berlin", 1, "#17A77B", "#2B0F3A", "Bicycle workshop and store"),
        // health
        M("linde", "Apotheke Linde", "health", "Kreuzberg, Berlin", 3, "#D7263D", "#FFFFFF", "Pharmacy"),
        M("sommer", "Praxis Dr. Sommer", "health", "Mitte, Berlin", 0, "#17A77B", "#E9E4F7", "Dental practice"),
        M("optik", "Optik Klar", "health", "Charlottenburg, Berlin", 6, "#2B0F3A", "#B79CFF", "Optician"),
        M("forma", "Forma Studio", "health", "Kreuzberg, Berlin", 4, "#FF8FD6", "#2B0F3A", "Gym and climbing wall"),
        // entertainment
        M("arsenal", "Kino Arsenal", "entertainment", "Tiergarten, Berlin", 5, "#8E1F6B", "#FFB21F", "Repertory cinema"),
        M("sonar", "Klub Sonar", "entertainment", "Friedrichshain, Berlin", 7, "#111111", "#C6F432", "Club and concert hall"),
        M("insel", "Museum Insel", "entertainment", "Mitte, Berlin", 2, "#B79CFF", "#2B0F3A", "Museum admission"),
        // bills
        M("linde-hv", "Hausverwaltung Linde", "home", "Berlin", 1, "#2B0F3A", "#E9E4F7", "Property management · rent"),
        M("voltaic", "Voltaic Energie", "home", "Berlin", 3, "#FFB21F", "#2B0F3A", "Electricity and heating"),
        M("fibra", "Fibra Nord", "home", "Berlin", 6, "#6A2BFF", "#FFFFFF", "Fibre broadband"),
        M("aegir", "Aegir Versicherung", "home", "Hamburg", 0, "#1D4E89", "#C6F432", "Contents and liability insurance"),
        M("wasser", "Stadtwerke Wasser", "home", "Berlin", 4, "#17A77B", "#FFFFFF", "Water utility"),
        M("lumo", "Lumo Mobile", "home", "Online", 7, "#FF6A4D", "#FFFFFF", "Mobile plan", online: true),
        // subscriptions
        M("kinoplus", "Kino+", "subscriptions", "Online", 5, "#111111", "#FF6A4D", "Film streaming", online: true),
        M("tonwerk", "Tonwerk", "subscriptions", "Online", 2, "#C6F432", "#2B0F3A", "Music streaming", online: true),
        M("papier", "Papier Journal", "subscriptions", "Online", 1, "#F4F0DC", "#2B0F3A", "Digital newspaper", online: true),
        M("kumo", "Kumo Cloud", "subscriptions", "Online", 6, "#B79CFF", "#FFFFFF", "Cloud storage", online: true),
        M("lexi", "Lexi Pro", "subscriptions", "Online", 4, "#17A77B", "#C6F432", "Language lessons", online: true),
        // income
        M("nordlys", "Atelier Nordlys GmbH", "income", "Berlin", 0, "#2B0F3A", "#C6F432", "Employer"),
        M("halm", "Studio Halm", "income", "Leipzig", 3, "#FF8FD6", "#2B0F3A", "Freelance client"),
        M("finanzamt", "Finanzamt Berlin", "income", "Berlin", 7, "#8F84A6", "#FFFFFF", "Tax office"),
        M("fauve", "Fauve Bank", "income", "Berlin", 2, "#6A2BFF", "#C6F432", "Your bank"),
        // travel
        M("sol", "Aerolinea Sol", "travel", "Online", 5, "#FFB21F", "#D7263D", "Airline", online: true),
        M("ringblick", "Hotel Ringblick", "travel", "Vienna", 1, "#8E1F6B", "#F4F0DC", "Hotel", "AT"),
        M("stern", "Kaffeehaus Stern", "dining", "Vienna", 2, "#3B2A20", "#F2C230", "Coffee house", "AT"),
        M("franz", "Beisl Franz", "dining", "Vienna", 7, "#17A77B", "#F4F0DC", "Tavern", "AT"),
        M("alfama", "Hotel Alfama Azul", "travel", "Lisbon", 6, "#1D4E89", "#FFFFFF", "Hotel", "PT"),
        M("aurora", "Pastelaria Aurora", "dining", "Lisbon", 4, "#F2C230", "#1D4E89", "Bakery", "PT"),
        M("tasca", "Tasca do Sal", "dining", "Lisbon", 0, "#D7263D", "#F4F0DC", "Seafood tavern", "PT"),
        M("eletrico", "Elétrico 28", "transport", "Lisbon", 3, "#F2C230", "#111111", "Tram tickets", "PT"),
        M("miradouro", "Miradouro Bar", "entertainment", "Lisbon", 5, "#FF6A4D", "#2B0F3A", "Rooftop bar", "PT"),
        M("nyhavn", "Hotel Nyhavn Kvarter", "travel", "Copenhagen", 2, "#D7263D", "#FFFFFF", "Hotel", "DK"),
        M("lys", "Kaffebar Lys", "dining", "Copenhagen", 6, "#F4F0DC", "#2B0F3A", "Coffee bar", "DK"),
        M("smorre", "Smørrebrød Hus", "dining", "Copenhagen", 1, "#17A77B", "#F2C230", "Open sandwiches", "DK"),
        M("kanal", "Kanal Tours", "entertainment", "Copenhagen", 4, "#1D4E89", "#C6F432", "Harbour boat tours", "DK"),
        M("asagao", "Ryokan Asagao", "travel", "Tokyo", 7, "#2B0F3A", "#FF8FD6", "Traditional inn", "JP"),
        M("mori", "Kissaten Mori", "dining", "Tokyo", 3, "#3B2A20", "#F4F0DC", "Coffee house", "JP"),
        M("tsuki", "Izakaya Tsuki", "dining", "Tokyo", 0, "#D7263D", "#111111", "Izakaya", "JP"),
        M("suica", "Metro Suica", "transport", "Tokyo", 5, "#17A77B", "#FFFFFF", "Metro top-up", "JP"),
        M("depato", "Depato Ginza", "shopping", "Tokyo", 2, "#B79CFF", "#111111", "Department store", "JP"),
        M("teamlab", "Hikari Museum", "entertainment", "Tokyo", 6, "#6A2BFF", "#FF8FD6", "Digital art museum", "JP"),
    };

    public static readonly Recipient[] Recipients =
    {
        new() { Id = "jonas", Name = "Jonas Brandt", Iban = "DE55 3704 0044 0532 0130 00", Bank = "Rheinbank Köln", Tint = "#6A2BFF" },
        new() { Id = "mira", Name = "Mira Okafor", Iban = "DE21 5001 0517 5407 3249 31", Bank = "Mainkredit Frankfurt", Tint = "#FF6A4D" },
        new() { Id = "lukas", Name = "Lukas Weiss", Iban = "AT61 1904 3002 3457 3201", Bank = "Donaubank Wien", Tint = "#17A77B" },
        new() { Id = "sofia", Name = "Sofia Lindqvist", Iban = "SE45 5000 0000 0583 9825 7466", Bank = "Nordkap Stockholm", Tint = "#FFB21F" },
        new() { Id = "aiko", Name = "Aiko Tanaka", Iban = "DE89 3704 0044 0532 0888 12", Bank = "Rheinbank Köln", Tint = "#FF8FD6" },
        new() { Id = "emre", Name = "Emre Yilmaz", Iban = "DE02 1203 0000 0000 2020 51", Bank = "Spreebank Berlin", Tint = "#8E1F6B" },
        new() { Id = "clara", Name = "Clara Moreau", Iban = "FR14 2004 1010 0505 0001 3M02 606", Bank = "Crédit Lumière Paris", Tint = "#B79CFF" },
        new() { Id = "hv", Name = "Hausverwaltung Linde", Iban = "DE75 5121 0800 1245 1261 99", Bank = "Spreebank Berlin", Tint = "#2B0F3A", Kind = "BUSINESS" },
        new() { Id = "halmr", Name = "Studio Halm", Iban = "DE27 8607 0000 0123 4567 00", Bank = "Pleißebank Leipzig", Tint = "#1D4E89", Kind = "BUSINESS" },
        new() { Id = "kita", Name = "Kollektiv Garten e.V.", Iban = "DE90 4306 0967 1023 4560 01", Bank = "Gemeinschaftsbank", Tint = "#1E6B45", Kind = "BUSINESS" },
    };

    public static readonly Rule[] Rules =
    {
        new() { Id = "salary", Title = "Salary", MerchantId = "nordlys", AccountId = "everyday", Amount = 4280.00m, Day = 25, ShiftWeekend = true, CategoryId = "income", Method = "SEPA credit", Kind = RuleKind.Salary },
        new() { Id = "funding", Title = "Household funding", MerchantId = "acct:household", AccountId = "everyday", CounterId = "household", Amount = -1450.00m, Day = 1, CategoryId = "transfer", Method = "Standing order", Kind = RuleKind.Funding },
        new() { Id = "rent", Title = "Rent", MerchantId = "linde-hv", AccountId = "household", Amount = -1180.00m, Day = 2, CategoryId = "home", Method = "Standing order", Kind = RuleKind.Bill },
        new() { Id = "energy", Title = "Electricity & heating", MerchantId = "voltaic", AccountId = "household", Amount = -74.00m, Day = 5, CategoryId = "home", Method = "Direct debit", Kind = RuleKind.Bill },
        new() { Id = "broadband", Title = "Broadband", MerchantId = "fibra", AccountId = "household", Amount = -39.90m, Day = 8, CategoryId = "home", Method = "Direct debit", Kind = RuleKind.Bill },
        new() { Id = "insurance", Title = "Insurance", MerchantId = "aegir", AccountId = "household", Amount = -28.50m, Day = 12, CategoryId = "home", Method = "Direct debit", Kind = RuleKind.Bill },
        new() { Id = "water", Title = "Water", MerchantId = "wasser", AccountId = "household", Amount = -31.00m, Day = 14, CategoryId = "home", Method = "Direct debit", Kind = RuleKind.Bill },
        new() { Id = "mobile", Title = "Mobile plan", MerchantId = "lumo", AccountId = "everyday", Amount = -19.00m, Day = 15, CategoryId = "home", Method = "Direct debit", Kind = RuleKind.Bill },
        new() { Id = "gym", Title = "Gym membership", MerchantId = "forma", AccountId = "everyday", Amount = -34.00m, Day = 1, CategoryId = "health", Method = "Direct debit", Kind = RuleKind.Subscription },
        new() { Id = "transit", Title = "Transit pass", MerchantId = "atlas", AccountId = "everyday", Amount = -49.00m, Day = 28, CategoryId = "transport", Method = "Direct debit", Kind = RuleKind.Subscription },
        new() { Id = "music", Title = "Music streaming", MerchantId = "tonwerk", AccountId = "credit", Amount = -9.99m, Day = 3, CategoryId = "subscriptions", Method = "Credit ••7730 · Recurring", Kind = RuleKind.Subscription },
        new() { Id = "film", Title = "Film streaming", MerchantId = "kinoplus", AccountId = "credit", Amount = -11.99m, Day = 10, CategoryId = "subscriptions", Method = "Credit ••7730 · Recurring", Kind = RuleKind.Subscription },
        new() { Id = "news", Title = "Newspaper", MerchantId = "papier", AccountId = "credit", Amount = -7.50m, Day = 18, CategoryId = "subscriptions", Method = "Credit ••7730 · Recurring", Kind = RuleKind.Subscription },
        new() { Id = "cloud", Title = "Cloud storage", MerchantId = "kumo", AccountId = "credit", Amount = -2.99m, Day = 21, CategoryId = "subscriptions", Method = "Credit ••7730 · Recurring", Kind = RuleKind.Subscription },
        new() { Id = "lexi", Title = "Language lessons", MerchantId = "lexi", AccountId = "credit", Amount = -12.00m, Day = 23, CategoryId = "subscriptions", Method = "Credit ••7730 · Recurring", Kind = RuleKind.Subscription, Start = new DateTime(2026, 3, 1) },
        new() { Id = "save-reserve", Title = "Monthly saving", MerchantId = "acct:reserve", AccountId = "everyday", CounterId = "reserve", Amount = -600.00m, Day = 26, CategoryId = "transfer", Method = "Standing order", Kind = RuleKind.Saving },
        new() { Id = "save-horizon", Title = "Long-term saving", MerchantId = "acct:horizon", AccountId = "everyday", CounterId = "horizon", Amount = -200.00m, Day = 27, CategoryId = "transfer", Method = "Standing order", Kind = RuleKind.Saving },
    };

    public static readonly Trip[] Trips =
    {
        new(new DateTime(2025, 12, 27), new DateTime(2025, 12, 30), "Vienna", "€", 1m, new[] { "stern", "franz", "stern" }, 6, 64),
        new(new DateTime(2026, 4, 9), new DateTime(2026, 4, 14), "Lisbon", "€", 1m, new[] { "aurora", "tasca", "eletrico", "miradouro", "aurora" }, 3, 58),
        new(new DateTime(2026, 6, 19), new DateTime(2026, 6, 21), "Copenhagen", "kr", 7.46m, new[] { "lys", "smorre", "kanal", "lys" }, 45, 620),
        new(new DateTime(2026, 9, 18), new DateTime(2026, 9, 28), "Tokyo", "¥", 163.20m, new[] { "mori", "tsuki", "suica", "depato", "teamlab", "tsuki", "mori" }, 600, 11800),
    };

    public static readonly OneOff[] OneOffs =
    {
        new(new DateTime(2025, 11, 28), "credit", -1649.00m, "kabel", "shopping", "credit", "Laptop"),
        new(new DateTime(2025, 12, 5), "credit", -118.00m, "bahn", "travel", "credit", "Berlin – Wien return"),
        new(new DateTime(2025, 12, 19), "everyday", 1900.00m, "nordlys", "income", null, "Year-end bonus"),
        new(new DateTime(2025, 12, 30), "credit", -412.00m, "ringblick", "travel", "credit", "3 nights"),
        new(new DateTime(2026, 2, 7), "everyday", -1240.00m, "hausform", "shopping", "debit", "Sofa, delivery included"),
        new(new DateTime(2026, 3, 12), "everyday", -380.00m, "sommer", "health", "debit", "Treatment invoice"),
        new(new DateTime(2026, 3, 14), "credit", -286.40m, "sol", "travel", "credit", "BER – LIS return"),
        new(new DateTime(2026, 4, 14), "credit", -640.00m, "alfama", "travel", "credit", "5 nights"),
        new(new DateTime(2026, 5, 16), "everyday", -890.00m, "radtat", "shopping", "debit", "City bicycle"),
        new(new DateTime(2026, 5, 29), "credit", -164.90m, "sol", "travel", "credit", "BER – CPH return"),
        new(new DateTime(2026, 6, 11), "everyday", 612.40m, "finanzamt", "income", null, "Tax refund 2025"),
        new(new DateTime(2026, 6, 21), "credit", -458.45m, "nyhavn", "travel", "credit", "2 nights", "kr 3,420.00 · rate 7.46"),
        new(new DateTime(2026, 8, 12), "credit", -1084.00m, "sol", "travel", "credit", "BER – HND return"),
        new(new DateTime(2026, 9, 28), "credit", -906.86m, "asagao", "travel", "credit", "10 nights", "¥ 148,000 · rate 163.20"),
        new(new DateTime(2026, 10, 3), "everyday", -310.00m, "optik", "health", "debit", "Glasses"),
    };

    public static List<Goal> DefaultGoals() => new()
    {
        new() { Id = "goal-travel", Name = "Kyoto in spring", Kind = GoalKind.Travel, Target = 4500m, Saved = 2950m, Monthly = 250m, AccountId = "reserve" },
        new() { Id = "goal-home", Name = "A place of our own", Kind = GoalKind.Home, Target = 60000m, Saved = 17400m, Monthly = 200m, AccountId = "horizon" },
        new() { Id = "goal-emergency", Name = "Six months of calm", Kind = GoalKind.Emergency, Target = 12000m, Saved = 9000m, Monthly = 200m, AccountId = "reserve" },
        new() { Id = "goal-purchase", Name = "Rangefinder camera", Kind = GoalKind.Purchase, Target = 1400m, Saved = 620m, Monthly = 120m, AccountId = "reserve" },
    };

    public static List<CardState> DefaultCards() => new()
    {
        new() { Id = "debit", Name = "Everyday Debit", Form = "PHYSICAL", AccountId = "everyday", Last4 = "4417", Expiry = "09/29", Style = 0, Limit = 2500m, LimitMax = 5000m },
        new() { Id = "virtual", Name = "Online Virtual", Form = "VIRTUAL", AccountId = "everyday", Last4 = "9025", Expiry = "02/28", Style = 5, Limit = 800m, LimitMax = 3000m, Contactless = false },
        new() { Id = "credit", Name = "Fauve Credit", Form = "PHYSICAL", AccountId = "credit", Last4 = "7730", Expiry = "11/28", Style = 4, Limit = 3000m, LimitMax = 6000m },
    };
}
