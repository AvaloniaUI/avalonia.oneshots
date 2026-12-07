using System;
using System.Collections.Generic;
using System.Linq;

namespace Etalon.Core;

public enum Shape { Normal, Rectangular, UShaped, Triangular }

public sealed class BudgetItem
{
    public required string Symbol { get; init; }
    public required string Source { get; init; }
    public required string Type { get; init; }
    public required Shape Shape { get; init; }
    public required double Estimate { get; init; }   // half-width or quoted value
    public required double Divisor { get; init; }
    public required double Sensitivity { get; init; }
    public required string Basis { get; init; }
    public double U => Estimate / Divisor * Math.Abs(Sensitivity);
    public double Share { get; set; }               // fraction of combined variance
    public string ShapeName => Shape switch
    {
        Shape.Normal => "Normal",
        Shape.Rectangular => "Rectangular",
        Shape.UShaped => "U-shaped",
        _ => "Triangular"
    };
    public string DivisorText => Divisor switch
    {
        1 => "1",
        2 => "2",
        _ when Math.Abs(Divisor - Math.Sqrt(3)) < 1e-6 => "√3",
        _ when Math.Abs(Divisor - Math.Sqrt(2)) < 1e-6 => "√2",
        _ when Math.Abs(Divisor - Math.Sqrt(6)) < 1e-6 => "√6",
        _ when Math.Abs(Divisor - 2 * Math.Sqrt(3)) < 1e-6 => "2√3",
        _ => Divisor.ToString("F3", Palette.Inv)
    };
}

public sealed class Budget
{
    public required IReadOnlyList<BudgetItem> Items { get; init; }
    public required double Uc { get; init; }
    public required double K { get; init; }
    public required double Coverage { get; init; }
    public double Expanded => K * Uc;

    /// <summary>Uncertainty of a single corrected reading excluding the curve term, used for point-wise bands.</summary>
    public required double UcNoFit { get; init; }
}

public static class Stats
{
    /// <summary>Error function, Abramowitz &amp; Stegun 7.1.26 (|ε| &lt; 1.5e−7).</summary>
    public static double Erf(double x)
    {
        var s = Math.Sign(x);
        x = Math.Abs(x);
        var t = 1 / (1 + 0.3275911 * x);
        var y = 1 - ((((1.061405429 * t - 1.453152027) * t + 1.421413741) * t - 0.284496736) * t + 0.254829592) * t * Math.Exp(-x * x);
        return s * y;
    }

    public static double CoverageForK(double k) => Erf(k / Math.Sqrt(2));

    /// <summary>Inverse standard normal CDF (Acklam).</summary>
    public static double InvNorm(double p)
    {
        p = Math.Clamp(p, 1e-12, 1 - 1e-12);
        double[] a = [-3.969683028665376e+01, 2.209460984245205e+02, -2.759285104469687e+02, 1.383577518672690e+02, -3.066479806614716e+01, 2.506628277459239e+00];
        double[] b = [-5.447609879822406e+01, 1.615858368580409e+02, -1.556989798598866e+02, 6.680131188771972e+01, -1.328068155288572e+01];
        double[] c = [-7.784894002430293e-03, -3.223964580411365e-01, -2.400758277161838e+00, -2.549732539343734e+00, 4.374664141464968e+00, 2.938163982698783e+00];
        double[] d = [7.784695709041462e-03, 3.224671290700398e-01, 2.445134137142996e+00, 3.754408661907416e+00];
        const double pl = 0.02425;
        double q, r;
        if (p < pl)
        {
            q = Math.Sqrt(-2 * Math.Log(p));
            return (((((c[0] * q + c[1]) * q + c[2]) * q + c[3]) * q + c[4]) * q + c[5]) / ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1);
        }
        if (p > 1 - pl)
        {
            q = Math.Sqrt(-2 * Math.Log(1 - p));
            return -(((((c[0] * q + c[1]) * q + c[2]) * q + c[3]) * q + c[4]) * q + c[5]) / ((((d[0] * q + d[1]) * q + d[2]) * q + d[3]) * q + 1);
        }
        q = p - 0.5;
        r = q * q;
        return (((((a[0] * r + a[1]) * r + a[2]) * r + a[3]) * r + a[4]) * r + a[5]) * q / (((((b[0] * r + b[1]) * r + b[2]) * r + b[3]) * r + b[4]) * r + 1);
    }

    public static double KForCoverage(double p) => InvNorm((1 + p) / 2);

    public static double NormalPdf(double x, double sigma)
        => sigma <= 0 ? 0 : Math.Exp(-0.5 * x * x / (sigma * sigma)) / (sigma * Math.Sqrt(2 * Math.PI));

    /// <summary>PDF of a zero-mean distribution of the given shape and standard uncertainty.</summary>
    public static double ShapePdf(Shape shape, double x, double u)
    {
        if (u <= 0) return 0;
        switch (shape)
        {
            case Shape.Normal: return NormalPdf(x, u);
            case Shape.Rectangular:
            {
                var a = u * Math.Sqrt(3);
                return Math.Abs(x) <= a ? 1 / (2 * a) : 0;
            }
            case Shape.Triangular:
            {
                var a = u * Math.Sqrt(6);
                return Math.Abs(x) <= a ? (a - Math.Abs(x)) / (a * a) : 0;
            }
            default:
            {
                var a = u * Math.Sqrt(2);
                var ax = Math.Abs(x);
                return ax < a * 0.995 ? 1 / (Math.PI * Math.Sqrt(a * a - x * x)) : (ax < a ? 1 / (Math.PI * Math.Sqrt(a * a - (a * 0.995) * (a * 0.995))) : 0);
            }
        }
    }

    public static double ShapeHalfWidth(Shape shape, double u) => shape switch
    {
        Shape.Normal => 4 * u,
        Shape.Rectangular => u * Math.Sqrt(3),
        Shape.Triangular => u * Math.Sqrt(6),
        _ => u * Math.Sqrt(2)
    };

    /// <summary>
    /// Numerically convolves the contributions to obtain the distribution of the combined error,
    /// sampled on <paramref name="n"/> points over ±<paramref name="halfRange"/>.
    /// </summary>
    public static double[] Convolve(IEnumerable<(Shape Shape, double U)> parts, double halfRange, int n)
    {
        var dx = 2 * halfRange / (n - 1);
        var mid = (n - 1) / 2;
        var acc = new double[n];
        acc[mid] = 1 / dx;
        foreach (var (shape, u) in parts.Where(p => p.U > halfRange * 1e-4))
        {
            var kHalf = (int)Math.Ceiling(ShapeHalfWidth(shape, u) / dx);
            kHalf = Math.Min(kHalf, n - 1);
            var kernel = new double[2 * kHalf + 1];
            double sum = 0;
            for (var i = -kHalf; i <= kHalf; i++)
            {
                // Average the density over the cell so narrow rectangles are not aliased.
                double v = 0;
                for (var s = -2; s <= 2; s++) v += ShapePdf(shape, (i + s * 0.2) * dx, u);
                kernel[i + kHalf] = v / 5;
                sum += kernel[i + kHalf];
            }
            if (sum <= 0) continue;
            for (var i = 0; i < kernel.Length; i++) kernel[i] /= sum * dx;

            var next = new double[n];
            for (var i = 0; i < n; i++)
            {
                if (acc[i] == 0) continue;
                var ai = acc[i] * dx;
                for (var j = -kHalf; j <= kHalf; j++)
                {
                    var t = i + j;
                    if ((uint)t < (uint)n) next[t] += ai * kernel[j + kHalf];
                }
            }
            acc = next;
        }
        return acc;
    }
}

public sealed class Rng(int seed)
{
    private readonly Random _r = new(seed);
    private double? _spare;

    public double Next() => _r.NextDouble();

    public double Gauss()
    {
        if (_spare is { } s) { _spare = null; return s; }
        double u, v, q;
        do
        {
            u = _r.NextDouble() * 2 - 1;
            v = _r.NextDouble() * 2 - 1;
            q = u * u + v * v;
        } while (q >= 1 || q == 0);
        var m = Math.Sqrt(-2 * Math.Log(q) / q);
        _spare = v * m;
        return u * m;
    }
}
