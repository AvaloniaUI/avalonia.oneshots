using System;
using System.Globalization;

namespace FauveBank.Services;

/// <summary>Formatting helpers. Everything goes through the invariant culture so the browser build matches desktop.</summary>
public static class Money
{
    public const string Mask = "••••";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Format(decimal value, bool sign = false, bool cents = true)
    {
        var abs = Math.Abs(value);
        var body = abs.ToString(cents ? "#,##0.00" : "#,##0", Inv);
        var prefix = value < 0 ? "−" : sign && value > 0 ? "+" : "";
        return $"{prefix}€{body}";
    }

    public static string Whole(decimal value) => Math.Floor(Math.Abs(value)).ToString("#,##0", Inv);

    public static string Cents(decimal value)
    {
        var abs = Math.Abs(value);
        var c = (int)Math.Round((abs - Math.Floor(abs)) * 100m);
        if (c == 100) c = 99;
        return "." + c.ToString("00", Inv);
    }

    public static string Percent(double fraction, bool sign = false)
    {
        var p = fraction * 100;
        var prefix = p < 0 ? "−" : sign && p > 0 ? "+" : "";
        return prefix + Math.Abs(p).ToString("0.#", Inv) + "%";
    }

    public static string Day(DateTime d) => d.ToString("d MMM yyyy", Inv);
    public static string DayShort(DateTime d) => d.ToString("d MMM", Inv);
    public static string Month(DateTime d) => d.ToString("MMMM yyyy", Inv);
    public static string Time(DateTime d) => d.ToString("HH:mm", Inv);
    public static string Upper(string s) => s.ToUpperInvariant();
}

/// <summary>App-wide privacy switch. Money controls listen to it and mask themselves.</summary>
public static class Privacy
{
    private static bool _hidden;
    public static event Action? Changed;

    public static bool Hidden
    {
        get => _hidden;
        set
        {
            if (_hidden == value) return;
            _hidden = value;
            Changed?.Invoke();
        }
    }
}

/// <summary>Key/value persistence supplied by each head: localStorage in the browser, a file on desktop.</summary>
public interface IStateStore
{
    string? Load();
    void Save(string json);
}

public sealed class MemoryStateStore : IStateStore
{
    private string? _json;
    public string? Load() => _json;
    public void Save(string json) => _json = json;
}

public static class AppServices
{
    public static IStateStore Store { get; set; } = new MemoryStateStore();
}

/// <summary>Small deterministic generator so every launch produces the same history for a given day.</summary>
public struct Rng
{
    private uint _s;

    public Rng(int seed)
    {
        _s = unchecked((uint)seed * 2654435761u) ^ 0x9E3779B9u;
        if (_s == 0) _s = 0x1234567u;
        NextU(); NextU(); NextU();
    }

    private uint NextU()
    {
        _s ^= _s << 13;
        _s ^= _s >> 17;
        _s ^= _s << 5;
        return _s;
    }

    public double Next() => (NextU() & 0xFFFFFF) / (double)0x1000000;
    public int Int(int n) => n <= 0 ? 0 : (int)(Next() * n);
    public bool Chance(double p) => Next() < p;
    public T Pick<T>(T[] items) => items[Int(items.Length)];

    public decimal Amount(double lo, double hi, double skew = 1.6)
    {
        var v = lo + (hi - lo) * Math.Pow(Next(), skew);
        return Math.Round((decimal)v, 2);
    }
}
