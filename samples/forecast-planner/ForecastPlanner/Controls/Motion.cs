using System;
using System.Diagnostics;

namespace ForecastPlanner.Controls;

/// <summary>One shared clock and one switch for every custom-drawn animation in the app.</summary>
public static class Motion
{
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static bool _enabled = true;

    public static event Action? Changed;

    public static double Seconds => Clock.Elapsed.TotalSeconds;

    public static bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value)
                return;
            _enabled = value;
            Changed?.Invoke();
        }
    }
}
