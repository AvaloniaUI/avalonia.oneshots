using System;
using System.Collections.Generic;
using System.Linq;

namespace Etalon.Core;

public enum FitKind { Linear, Polynomial, Piecewise }

public sealed record Coefficient(string Symbol, string Name, double Value, string Text);

/// <summary>
/// Ordinary least-squares fit of sensor reading y against reference x on a set of basis functions.
/// The basis is evaluated on u = (x − c)/h, which keeps the normal equations well conditioned;
/// coefficients are converted back to the x domain for display.
/// </summary>
public sealed class Fit
{
    public FitKind Kind { get; }
    public int Order { get; }
    public bool Valid { get; private set; }
    public int N { get; private set; }
    public int P { get; private set; }
    public double Sse { get; private set; }
    public double S { get; private set; }
    public double R2 { get; private set; }
    public double AdjR2 { get; private set; }
    public double Rms { get; private set; }
    public double MaxAbs { get; private set; }
    public double[] KnotsX { get; private set; } = [];
    public IReadOnlyList<Coefficient> Coefficients { get; private set; } = [];

    private readonly double _c, _h;
    private readonly double[] _knotsU = [];
    private double[] _beta = [];
    private double[,] _cov = new double[0, 0];

    private Fit(FitKind kind, int order, double xmin, double xmax)
    {
        Kind = kind;
        Order = order;
        _c = (xmin + xmax) / 2;
        _h = Math.Max(1e-12, (xmax - xmin) / 2);
        if (kind == FitKind.Piecewise)
        {
            var segments = Math.Max(1, order);
            _knotsU = Enumerable.Range(1, segments - 1).Select(j => -1 + 2.0 * j / segments).ToArray();
            KnotsX = _knotsU.Select(k => _c + k * _h).ToArray();
        }
    }

    public int BasisCount => Kind switch
    {
        FitKind.Linear => 2,
        FitKind.Polynomial => Order + 1,
        _ => 2 + _knotsU.Length
    };

    public static string Describe(FitKind kind, int order) => kind switch
    {
        FitKind.Linear => "Linear least squares",
        FitKind.Polynomial => $"Polynomial, degree {order}",
        _ => $"Piecewise linear, {order} segments"
    };

    private void Basis(double x, Span<double> phi)
    {
        var u = (x - _c) / _h;
        switch (Kind)
        {
            case FitKind.Linear:
                phi[0] = 1; phi[1] = u; break;
            case FitKind.Polynomial:
                var p = 1.0;
                for (var k = 0; k <= Order; k++) { phi[k] = p; p *= u; }
                break;
            default:
                phi[0] = 1; phi[1] = u;
                for (var j = 0; j < _knotsU.Length; j++) phi[2 + j] = Math.Max(0, u - _knotsU[j]);
                break;
        }
    }

    public double Eval(double x)
    {
        if (!Valid) return x;
        Span<double> phi = stackalloc double[P];
        Basis(x, phi);
        var y = 0.0;
        for (var i = 0; i < P; i++) y += _beta[i] * phi[i];
        return y;
    }

    /// <summary>Leverage φᵀ(ΦᵀΦ)⁻¹φ: the variance of the fitted mean in units of s².</summary>
    public double Leverage(double x)
    {
        if (!Valid) return 0;
        Span<double> phi = stackalloc double[P];
        Basis(x, phi);
        var lev = 0.0;
        for (var i = 0; i < P; i++)
            for (var j = 0; j < P; j++)
                lev += phi[i] * _cov[i, j] * phi[j];
        return Math.Max(0, lev);
    }

    /// <summary>Standard uncertainty of the fitted curve at x.</summary>
    public double MeanStdErr(double x) => S * Math.Sqrt(Leverage(x));

    public static Fit Compute(FitKind kind, int order, IReadOnlyList<(double X, double Y)> pts, double xmin, double xmax)
    {
        var fit = new Fit(kind, order, xmin, xmax);
        var p = fit.BasisCount;
        fit.P = p;
        fit.N = pts.Count;
        if (pts.Count < p) return fit;

        var ata = new double[p, p];
        var aty = new double[p];
        var phi = new double[p];
        foreach (var (x, y) in pts)
        {
            fit.Basis(x, phi);
            for (var i = 0; i < p; i++)
            {
                aty[i] += phi[i] * y;
                for (var j = 0; j < p; j++) ata[i, j] += phi[i] * phi[j];
            }
        }
        for (var i = 0; i < p; i++) ata[i, i] += 1e-12;
        var inv = Invert(ata);
        if (inv == null) return fit;

        var beta = new double[p];
        for (var i = 0; i < p; i++)
            for (var j = 0; j < p; j++) beta[i] += inv[i, j] * aty[j];

        fit._beta = beta;
        fit._cov = inv;
        fit.Valid = true;

        double sse = 0, maxAbs = 0, mean = pts.Average(q => q.Y), sst = 0;
        foreach (var (x, y) in pts)
        {
            var r = y - fit.Eval(x);
            sse += r * r;
            maxAbs = Math.Max(maxAbs, Math.Abs(r));
            sst += (y - mean) * (y - mean);
        }
        var dof = pts.Count - p;
        fit.Sse = sse;
        fit.S = dof > 0 ? Math.Sqrt(sse / dof) : 0;
        fit.Rms = Math.Sqrt(sse / pts.Count);
        fit.MaxAbs = maxAbs;
        fit.R2 = sst > 0 ? 1 - sse / sst : 1;
        fit.AdjR2 = dof > 0 && sst > 0 ? 1 - (sse / dof) / (sst / (pts.Count - 1)) : fit.R2;
        fit.Coefficients = fit.BuildCoefficients(xmin, xmax);
        return fit;
    }

    private IReadOnlyList<Coefficient> BuildCoefficients(double xmin, double xmax)
    {
        var list = new List<Coefficient>();
        if (Kind == FitKind.Piecewise)
        {
            var edges = new List<double> { xmin };
            edges.AddRange(KnotsX);
            edges.Add(xmax);
            for (var s = 0; s < edges.Count - 1; s++)
            {
                double a = edges[s], b = edges[s + 1];
                var ya = Eval(a);
                var yb = Eval(b);
                var m = (yb - ya) / (b - a);
                var q = ya - m * a;
                list.Add(new Coefficient($"m{Sub(s + 1)}", $"slope, segment {s + 1}", m, Palette.Sci(m)));
                list.Add(new Coefficient($"b{Sub(s + 1)}", $"intercept, segment {s + 1}", q, Palette.Sci(q)));
            }
            return list;
        }

        // Expand Σ βₖ ((x − c)/h)ᵏ into Σ aⱼ xʲ.
        var deg = P - 1;
        var a2 = new double[P];
        for (var k = 0; k <= deg; k++)
            for (var j = 0; j <= k; j++)
                a2[j] += _beta[k] * Binom(k, j) * Math.Pow(1 / _h, j) * Math.Pow(-_c / _h, k - j);
        for (var j = 0; j <= deg; j++)
        {
            var name = j switch { 0 => "zero offset", 1 => "sensitivity", 2 => "quadratic term", 3 => "cubic term", _ => $"order {j} term" };
            list.Add(new Coefficient($"a{Sub(j)}", name, a2[j], Palette.Sci(a2[j])));
        }
        return list;
    }

    private static string Sub(int n)
    {
        const string sub = "₀₁₂₃₄₅₆₇₈₉";
        var s = "";
        foreach (var ch in n.ToString(Palette.Inv)) s += sub[ch - '0'];
        return s;
    }

    private static double Binom(int n, int k)
    {
        double r = 1;
        for (var i = 1; i <= k; i++) r = r * (n - k + i) / i;
        return r;
    }

    private static double[,]? Invert(double[,] m)
    {
        var n = m.GetLength(0);
        var a = (double[,])m.Clone();
        var inv = new double[n, n];
        for (var i = 0; i < n; i++) inv[i, i] = 1;
        for (var col = 0; col < n; col++)
        {
            var piv = col;
            for (var r = col + 1; r < n; r++)
                if (Math.Abs(a[r, col]) > Math.Abs(a[piv, col])) piv = r;
            if (Math.Abs(a[piv, col]) < 1e-14) return null;
            if (piv != col)
                for (var c = 0; c < n; c++)
                {
                    (a[col, c], a[piv, c]) = (a[piv, c], a[col, c]);
                    (inv[col, c], inv[piv, c]) = (inv[piv, c], inv[col, c]);
                }
            var d = a[col, col];
            for (var c = 0; c < n; c++) { a[col, c] /= d; inv[col, c] /= d; }
            for (var r = 0; r < n; r++)
            {
                if (r == col) continue;
                var f = a[r, col];
                if (f == 0) continue;
                for (var c = 0; c < n; c++) { a[r, c] -= f * a[col, c]; inv[r, c] -= f * inv[col, c]; }
            }
        }
        return inv;
    }
}
