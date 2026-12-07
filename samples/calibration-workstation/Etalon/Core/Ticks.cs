using System;
using System.Collections.Generic;

namespace Etalon.Core;

public static class Ticks
{
    /// <summary>A 1-2-5 step that gives roughly <paramref name="target"/> divisions over the range.</summary>
    public static double Nice(double range, double target)
    {
        if (range <= 0 || double.IsNaN(range)) return 1;
        var raw = range / Math.Max(1, target);
        var mag = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        var n = raw / mag;
        var step = n < 1.5 ? 1 : n < 3.5 ? 2 : n < 7.5 ? 5 : 10;
        return step * mag;
    }

    public static int MinorDivisions(double step)
    {
        var mag = Math.Pow(10, Math.Floor(Math.Log10(step)));
        var n = Math.Round(step / mag);
        return n == 2 ? 4 : 5;
    }

    public static IEnumerable<double> Range(double min, double max, double step)
    {
        if (step <= 0) yield break;
        var start = Math.Ceiling(min / step - 1e-9) * step;
        for (var v = start; v <= max + step * 1e-9; v += step)
            yield return Math.Abs(v) < step * 1e-9 ? 0 : v;
    }

    public static int Decimals(double step)
        => Math.Max(0, (int)Math.Ceiling(-Math.Log10(step) - 1e-9));
}
