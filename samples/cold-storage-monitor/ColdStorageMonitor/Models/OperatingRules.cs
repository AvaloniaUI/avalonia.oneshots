using System;

namespace ColdStorageMonitor.Models;

/// <summary>Site rules that turn raw readings into priorities. Pure functions, no UI.</summary>
public static class OperatingRules
{
    public const double CriticalDeviationC = 2.0;
    public const double CriticalAfterSeconds = 60;
    public const double DoorAdvisorySeconds = 45;
    public const double DoorWarningSeconds = 90;

    public static Priority ClassifyTemperature(double temperature, double low, double high, double secondsOutOfRange)
    {
        var deviation = Deviation(temperature, low, high);
        if (deviation > 0)
        {
            return deviation >= CriticalDeviationC || secondsOutOfRange >= CriticalAfterSeconds
                ? Priority.P1
                : Priority.P2;
        }

        var margin = Math.Min(high - temperature, temperature - low);
        var nearLimit = Math.Max(0.4, (high - low) * 0.1);
        return margin <= nearLimit ? Priority.P3 : Priority.None;
    }

    /// <summary>Degrees outside the permitted band; 0 when in range.</summary>
    public static double Deviation(double temperature, double low, double high) =>
        temperature > high ? temperature - high
        : temperature < low ? low - temperature
        : 0;

    public static Priority ClassifyDoor(bool isOpen, double openSeconds) =>
        !isOpen ? Priority.None
        : openSeconds >= DoorWarningSeconds ? Priority.P2
        : openSeconds >= DoorAdvisorySeconds ? Priority.P3
        : Priority.None;

    /// <summary>0 to 100 score from vibration, discharge temperature and oil pressure.</summary>
    public static int CompressorHealth(CompressorReading r)
    {
        if (r.Status == CompressorStatus.Fault)
        {
            return 0;
        }

        var score = 100.0;
        score -= Math.Clamp((r.VibrationMmS - 3.5) * 14, 0, 45);
        score -= Math.Clamp((r.DischargeTempC - 86) * 1.6, 0, 30);
        score -= Math.Clamp((2.6 - r.OilPressureBar) * 30, 0, 25);
        return (int)Math.Round(Math.Clamp(score, 1, 100));
    }

    public static Priority ClassifyCompressor(CompressorStatus status, int health) =>
        status == CompressorStatus.Fault ? Priority.P1
        : health < 60 ? Priority.P2
        : health < 75 ? Priority.P3
        : Priority.None;

    public static Priority ClassifyExpiry(TimeSpan remaining) =>
        remaining <= TimeSpan.Zero ? Priority.P1
        : remaining <= TimeSpan.FromHours(24) ? Priority.P2
        : remaining <= TimeSpan.FromHours(72) ? Priority.P3
        : Priority.None;
}
