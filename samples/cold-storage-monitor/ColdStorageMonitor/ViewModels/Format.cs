using System;
using System.Globalization;

namespace ColdStorageMonitor.ViewModels;

/// <summary>Text formatting shared by the view models. Culture-invariant so every browser shows the same thing.</summary>
internal static class Format
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Number(double value, string format = "0.0")
    {
        // A reading such as -0.04 would otherwise print as "-0.0".
        var text = value.ToString(format, Inv);
        return text.StartsWith('-') && text.AsSpan(1).IndexOfAnyExcept('0', '.', ',') < 0 ? text[1..] : text;
    }

    public static string Temp(double value) => $"{Number(value)} °C";

    public static string Clock(DateTime time) => time.ToString("HH:mm:ss", Inv);

    public static string Duration(double seconds) => Duration(TimeSpan.FromSeconds(Math.Max(0, seconds)));

    public static string Duration(TimeSpan span)
    {
        span = span.Duration();
        if (span.TotalSeconds < 60)
        {
            return $"{(int)span.TotalSeconds} s";
        }

        if (span.TotalMinutes < 60)
        {
            return $"{(int)span.TotalMinutes} m {span.Seconds:00} s";
        }

        if (span.TotalHours < 48)
        {
            return $"{(int)span.TotalHours} h {span.Minutes:00} m";
        }

        return $"{(int)span.TotalDays} d {span.Hours} h";
    }
}
