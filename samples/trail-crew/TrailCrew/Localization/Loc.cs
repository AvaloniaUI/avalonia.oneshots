using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;

namespace TrailCrew.Localization;

/// <summary>
/// Runtime localisation. Views read strings with {DynamicResource L_Key}; the strings live in a
/// merged ResourceDictionary that is swapped when the language changes, so every view updates.
/// View models read the same table through <see cref="T"/> and <see cref="F"/>.
/// </summary>
public static class Loc
{
    public static readonly string[] Codes = ["en", "es", "fr"];

    private static ResourceDictionary? _current;

    public static int Index { get; private set; }

    /// <summary>Short day names, indexed by <see cref="DayOfWeek"/>.</summary>
    public static string[] Days { get; private set; } = [];

    /// <summary>Short month names, January first.</summary>
    public static string[] Months { get; private set; } = [];

    public static event Action? Changed;

    /// <summary>Picks the language matching the device or browser, falling back to English.</summary>
    public static int Detect()
    {
        var index = Array.IndexOf(Codes, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        return index < 0 ? 0 : index;
    }

    public static void Apply(Application app, int index)
    {
        Index = Math.Clamp(index, 0, Codes.Length - 1);
        Days = T("Days").Split('|');
        Months = T("Months").Split('|');

        var dictionary = new ResourceDictionary();
        foreach (var (key, values) in Strings.Table)
            dictionary["L_" + key] = values[Index];

        // Add the new dictionary before removing the old one so no lookup ever misses.
        var merged = app.Resources.MergedDictionaries;
        merged.Add(dictionary);
        if (_current is not null)
            merged.Remove(_current);
        _current = dictionary;

        Changed?.Invoke();
    }

    public static string T(string key) =>
        Strings.Table.TryGetValue(key, out var values) ? values[Index] : key;

    public static string F(string key, params object[] args) =>
        string.Format(CultureInfo.InvariantCulture, T(key), args);

    /// <summary>A counted phrase: uses the "<key>One" entry when the count is exactly one.</summary>
    public static string Count(string key, int count) =>
        F(count == 1 ? key + "One" : key, count);

    /// <summary>Formats a number with the decimal separator of the current language.</summary>
    public static string Num(double value, int decimals = 1)
    {
        var text = Math.Round(value, decimals).ToString(decimals == 0 ? "0" : "0.#", CultureInfo.InvariantCulture);
        return Index == 0 ? text : text.Replace('.', ',');
    }

    /// <summary>"Sat 6 Dec" in the current language.</summary>
    public static string Date(DateTime date) =>
        $"{Days[(int)date.DayOfWeek]} {date.Day} {Months[date.Month - 1]}";

    public static string Time(DateTime date) => date.ToString("HH:mm", CultureInfo.InvariantCulture);
}
