using System;

namespace Atrium.Models;

/// <summary>Deterministic helpers: string hashing that is the same in every process, and a small seeded RNG.</summary>
public static class Stable
{
    public static int Hash(string s)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (var c in s) { h ^= c; h *= 16777619; }
            return (int)(h & 0x7FFFFFFF);
        }
    }
}

/// <summary>A fast seeded generator (xorshift) so the hospital and its history come out the same every run.</summary>
public sealed class Rng
{
    ulong _s;
    public Rng(ulong seed) { _s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; Next(); }
    public ulong Next()
    {
        _s ^= _s << 13; _s ^= _s >> 7; _s ^= _s << 17;
        return _s;
    }
    public double NextDouble() => (Next() >> 11) * (1.0 / 9007199254740992.0);
    public int Int(int max) => max <= 0 ? 0 : (int)(NextDouble() * max);
    public int Int(int min, int max) => min + Int(max - min);
    public double Range(double a, double b) => a + (b - a) * NextDouble();
    public bool Chance(double p) => NextDouble() < p;
    public T Pick<T>(T[] items) => items[Int(items.Length)];
    /// <summary>Exponentially distributed value with the given mean.</summary>
    public double Exp(double mean) => -Math.Log(1 - NextDouble() * 0.999999) * mean;
    /// <summary>Roughly log-normal value around the median with the given spread.</summary>
    public double LogNormal(double median, double spread)
    {
        double u1 = 1 - NextDouble(), u2 = NextDouble();
        double z = Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
        return median * Math.Exp(z * spread);
    }
}

/// <summary>Entirely fictional names, identifiers and care teams.</summary>
public static class Names
{
    static readonly string[] Given =
    [
        "Amara", "Bram", "Cecilia", "Dario", "Elin", "Felix", "Greta", "Hugo", "Ines", "Jonas", "Klara", "Luca",
        "Maren", "Nils", "Oona", "Pieter", "Rosa", "Sven", "Thea", "Ugo", "Vera", "Willem", "Yara", "Zofia",
        "Aksel", "Bianca", "Casper", "Delphine", "Emil", "Freya", "Gustav", "Hanne", "Ilse", "Joris", "Katja",
        "Lotte", "Matteo", "Noor", "Oskar", "Paula", "Quinn", "Ruben", "Saskia", "Tobias", "Ulla", "Valentin",
        "Wiebke", "Ximena", "Yusuf", "Zelda", "Agnes", "Benedikt", "Carmen", "Dagny", "Elias", "Fenna", "Giulia",
        "Hamza", "Isak", "Juliette", "Kasimir", "Linnea", "Mateo", "Nadia", "Olivier", "Pia", "Rafael", "Selma",
        "Teodor", "Ylva", "Anouk", "Bastian", "Clio", "Davide", "Esme", "Florin", "Gaia", "Henrik", "Iris", "Jakob",
    ];

    static readonly string[] Family =
    [
        "Albrecht", "Bergström", "Castell", "De Vries", "Eriksen", "Fontaine", "Galli", "Halvorsen", "Ibarra",
        "Janssen", "Kowalczyk", "Lindqvist", "Moreau", "Nieminen", "Ortega", "Petersen", "Quist", "Rossi",
        "Sandberg", "Tamm", "Urquhart", "Vasquez", "Weber", "Ylönen", "Zeller", "Aalto", "Brandt", "Calder",
        "Dahl", "Esposito", "Falk", "Grenier", "Holm", "Iversen", "Jaeger", "Keller", "Laurent", "Marino",
        "Novak", "Olsen", "Paredes", "Ricci", "Strand", "Thorsen", "Ulrich", "Varga", "Wallin", "Xavier",
        "Young", "Zanetti", "Arnaud", "Blom", "Carvalho", "Duval", "Engström", "Ferreira", "Gruber", "Hagen",
        "Ilić", "Jovanović", "Kaminski", "Lund", "Mendes", "Nyberg", "Okafor", "Pires", "Rask", "Sørensen",
    ];

    static readonly string[] Teams =
    [
        "Team Lindqvist", "Team Moreau", "Team Okafor", "Team Brandt", "Team Castell", "Team Halvorsen",
        "Team Ricci", "Team Novak", "Team Duval", "Team Strand", "Team Varga", "Team Arnaud",
    ];

    static readonly string[] Relations = ["partner", "daughter", "son", "parent", "sibling", "friend", "guardian"];
    static readonly string[] Languages = ["English", "English", "English", "Dutch", "French", "German", "Polish", "Portuguese", "Swedish", "Italian", "Spanish", "Arabic"];

    public static string Person(Rng r) => $"{r.Pick(Given)} {r.Pick(Family)}";
    public static string Team(Rng r) => r.Pick(Teams);
    public static string Language(Rng r) => r.Pick(Languages);
    public static string Kin(Rng r) => $"{r.Pick(Given)} {r.Pick(Family)} ({r.Pick(Relations)})";
    public static string PatientId(Rng r) => $"AU-{r.Int(100, 999)}-{r.Int(1000, 9999)}";

    public static readonly string[] Sources = ["Emergency", "Elective list", "GP referral", "Maternity triage", "Inter-hospital"];
    public static readonly string[] Destinations = ["Home", "Home with support", "Rehabilitation centre", "Community hospital", "Other hospital"];

    public static readonly (string Name, string Initials, string Zone, string Tint)[] Housekeepers =
    [
        ("Marta Ilić", "MI", "Levels G–1", "#E7A98B"),
        ("Joost Peeters", "JP", "Levels 1–2", "#8FC2A9"),
        ("Aino Laine", "AL", "Levels 2–3", "#94B4DE"),
        ("Rafael Duarte", "RD", "Levels 3–4", "#BCCB8B"),
        ("Signe Berg", "SB", "Levels 4–5", "#E8C47A"),
        ("Tomasz Wilk", "TW", "Levels 5–6", "#E3A6BF"),
        ("Léa Marchand", "LM", "Levels 6–G", "#BFA5DD"),
        ("Kofi Mensah", "KM", "Float", "#86C7C3"),
    ];
}
