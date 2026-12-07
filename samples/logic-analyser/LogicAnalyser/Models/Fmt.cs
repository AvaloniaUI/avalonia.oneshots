using System;
using System.Globalization;

namespace LogicAnalyser.Models;

/// <summary>Engineering-unit formatting shared by the ruler, overlays and table.</summary>
public static class Fmt
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] HexFormats = { "X1", "X1", "X2", "X3", "X4", "X5", "X6", "X7", "X8" };

    public static string Value(long v, int bits, bool hex, bool prefix)
    {
        if (!hex) return v.ToString(Inv);
        int digits = Math.Clamp((bits + 3) / 4, 1, 8);
        return (prefix ? "0x" : "") + v.ToString(HexFormats[digits], Inv);
    }

    public static string Duration(double seconds)
    {
        double a = Math.Abs(seconds);
        if (a < 1e-15) return "0 s";
        double scale;
        string unit;
        if (a >= 1) { scale = 1; unit = "s"; }
        else if (a >= 1e-3) { scale = 1e3; unit = "ms"; }
        else if (a >= 1e-6) { scale = 1e6; unit = "µs"; }
        else { scale = 1e9; unit = "ns"; }
        double v = seconds * scale;
        double av = Math.Abs(v);
        string f = av >= 100 ? "0.0" : av >= 10 ? "0.00" : "0.000";
        return v.ToString(f, Inv) + " " + unit;
    }

    public static string Time(double seconds) => (seconds >= 0 ? "+" : "") + Duration(seconds);

    public static string Frequency(double hz)
    {
        if (double.IsNaN(hz) || double.IsInfinity(hz) || hz <= 0) return "---";
        double scale;
        string unit;
        if (hz >= 1e6) { scale = 1e-6; unit = "MHz"; }
        else if (hz >= 1e3) { scale = 1e-3; unit = "kHz"; }
        else { scale = 1; unit = "Hz"; }
        double v = hz * scale;
        string f = v >= 100 ? "0.0" : v >= 10 ? "0.00" : "0.000";
        return v.ToString(f, Inv) + " " + unit;
    }

    public static string Rate(double samplesPerSecond) =>
        samplesPerSecond >= 1e6
            ? (samplesPerSecond / 1e6).ToString("0.###", Inv) + " MS/s"
            : (samplesPerSecond / 1e3).ToString("0.###", Inv) + " kS/s";

    public static string Count(int n) =>
        n >= 1_000_000
            ? (n / 1e6).ToString("0.##", Inv) + " M"
            : (n / 1e3).ToString("0.##", Inv) + " k";

    /// <summary>Ruler label for a tick at <paramref name="seconds"/> when ticks are <paramref name="step"/> apart.</summary>
    public static string Tick(double seconds, double step)
    {
        double scale;
        string unit;
        if (step >= 1) { scale = 1; unit = "s"; }
        else if (step >= 1e-3) { scale = 1e3; unit = "ms"; }
        else if (step >= 1e-6) { scale = 1e6; unit = "µs"; }
        else { scale = 1e9; unit = "ns"; }
        double stepInUnit = step * scale;
        int decimals = stepInUnit >= 1 ? 0 : (int)Math.Ceiling(-Math.Log10(stepInUnit) - 1e-9);
        decimals = Math.Clamp(decimals, 0, 3);
        double v = seconds * scale;
        if (Math.Abs(v) < 1e-9) return "0";
        return v.ToString("F" + decimals, Inv) + " " + unit;
    }

    public static string TickUnit(double step) =>
        step >= 1 ? "s" : step >= 1e-3 ? "ms" : step >= 1e-6 ? "µs" : "ns";

    public static string Num(double v, string format) => v.ToString(format, Inv);
}
