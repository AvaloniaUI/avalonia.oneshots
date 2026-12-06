using System;
using System.Collections.Generic;
using Avalonia;
using PcbThermal.Models;

namespace PcbThermal.Simulation;

/// <summary>A lumped thermal node for one power-dissipating part and the board cells it sits on.</summary>
public sealed class NodeLayout
{
    public required PcbComponent C { get; init; }
    public int[] Cells = [];
    public float[] W = [];
    public double Cap;
    public double Gcb;
    public double Surface;
    public double FinFactor;
    public int CentreCell;
}

/// <summary>Everything about a board's thermal grid that does not change while the simulation runs.</summary>
public sealed class ThermalLayout
{
    public BoardDesign Design { get; }
    public int Nx { get; }
    public int Ny { get; }
    public int N { get; }
    public double Cell { get; }
    public float[] Gx { get; }
    public float[] Gy { get; }
    public float[] ConvArea { get; }
    public float CellCap { get; }
    public NodeLayout[] Nodes { get; }
    public int[] NodeOf { get; }
    public float[] PassiveIdle { get; }
    public float[] PassiveLoad { get; }
    public double Dt { get; }

    public ThermalLayout(BoardDesign d)
    {
        Design = d;
        Cell = d.CellSize;
        Nx = (int)Math.Ceiling(d.Width / Cell - 1e-6);
        Ny = (int)Math.Ceiling(d.Height / Cell - 1e-6);
        N = Nx * Ny;
        CellCap = (float)(d.AreaHeatCapacity * Cell * Cell);

        // Per-cell copper factor: pours conduct better, keep-outs and drilled areas worse.
        var kf = new double[N];
        for (int j = 0; j < Ny; j++)
        for (int i = 0; i < Nx; i++)
        {
            var r = new Rect(i * Cell, j * Cell, Cell, Cell);
            double k = 1.0;
            foreach (var p in d.Pours) k += 0.7 * Overlap(r, p.Rect);
            foreach (var ko in d.Keepouts) k *= 1 - 0.7 * Overlap(r, ko);
            foreach (var h in d.Holes)
            {
                double dx = r.Center.X - h.X, dy = r.Center.Y - h.Y;
                if (dx * dx + dy * dy < Math.Pow(h.Drill / 2 + Cell * 0.35, 2)) k *= 0.25;
            }
            if (d.EdgeFingers is { } f) k *= 1 - 0.25 * Overlap(r, f);
            kf[j * Nx + i] = k;
        }

        Gx = new float[N];
        Gy = new float[N];
        for (int j = 0; j < Ny; j++)
        for (int i = 0; i < Nx; i++)
        {
            int k = j * Nx + i;
            if (i < Nx - 1) Gx[k] = (float)(d.SheetConductance * 2 * kf[k] * kf[k + 1] / (kf[k] + kf[k + 1]));
            if (j < Ny - 1) Gy[k] = (float)(d.SheetConductance * 2 * kf[k] * kf[k + Nx] / (kf[k] + kf[k + Nx]));
        }

        ConvArea = new float[N];
        for (int j = 0; j < Ny; j++)
        for (int i = 0; i < Nx; i++)
        {
            bool edge = i == 0 || j == 0 || i == Nx - 1 || j == Ny - 1;
            ConvArea[j * Nx + i] = (float)(Cell * Cell * 1.7 * (edge ? 1.3 : 1.0));
        }

        // Parts that dissipate meaningful power get their own node; the rest only add a little heat to their cell.
        var nodes = new List<NodeLayout>();
        NodeOf = new int[d.Components.Count];
        PassiveIdle = new float[N];
        PassiveLoad = new float[N];
        foreach (var c in d.Components)
        {
            NodeOf[c.Index] = -1;
            if (c.Power < 0.02 && !c.HeatsinkCapable)
            {
                int cell = CellAt(c.X, c.Y);
                PassiveIdle[cell] += (float)(c.Power * c.IdleFraction);
                PassiveLoad[cell] += (float)(c.Power * (1 - c.IdleFraction));
                continue;
            }
            var cells = new List<int>();
            var w = new List<float>();
            var b = c.Bounds;
            double sum = 0;
            int i0 = Math.Clamp((int)(b.X / Cell), 0, Nx - 1), i1 = Math.Clamp((int)(b.Right / Cell), 0, Nx - 1);
            int j0 = Math.Clamp((int)(b.Y / Cell), 0, Ny - 1), j1 = Math.Clamp((int)(b.Bottom / Cell), 0, Ny - 1);
            for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                double o = Overlap(new Rect(i * Cell, j * Cell, Cell, Cell), b);
                if (o <= 1e-4) continue;
                cells.Add(j * Nx + i);
                w.Add((float)o);
                sum += o;
            }
            if (cells.Count == 0)
            {
                cells.Add(CellAt(c.X, c.Y));
                w.Add(1);
                sum = 1;
            }
            for (int k = 0; k < w.Count; k++) w[k] = (float)(w[k] / sum);
            NodeOf[c.Index] = nodes.Count;
            nodes.Add(new NodeLayout
            {
                C = c, Cells = cells.ToArray(), W = w.ToArray(),
                Cap = Math.Max(0.004, c.Area * Math.Max(0.4, c.BodyHeight) * 0.0022),
                Gcb = 1.0 / c.ThetaJB,
                Surface = c.Area + 2 * (c.W + c.H) * c.BodyHeight,
                FinFactor = Math.Clamp(Math.Sqrt(c.Area / 40.0), 0.5, 2.5),
                CentreCell = CellAt(c.X, c.Y),
            });
        }
        Nodes = nodes.ToArray();

        // Largest stable explicit step: dt < C / sum(G) for every cell.
        var nodeG = new double[N];
        foreach (var n in Nodes)
            for (int k = 0; k < n.Cells.Length; k++) nodeG[n.Cells[k]] += n.Gcb * n.W[k];
        double worst = 0;
        for (int j = 0; j < Ny; j++)
        for (int i = 0; i < Nx; i++)
        {
            int k = j * Nx + i;
            double g = Gx[k] + Gy[k] + (i > 0 ? Gx[k - 1] : 0) + (j > 0 ? Gy[k - Nx] : 0);
            g += ConvArea[k] * 60e-6 + nodeG[k];
            worst = Math.Max(worst, g);
        }
        Dt = 0.8 * CellCap / worst;
    }

    private static double Overlap(Rect cell, Rect r)
    {
        double w = Math.Min(cell.Right, r.Right) - Math.Max(cell.X, r.X);
        double h = Math.Min(cell.Bottom, r.Bottom) - Math.Max(cell.Y, r.Y);
        return w <= 0 || h <= 0 ? 0 : w * h / (cell.Width * cell.Height);
    }

    public int CellAt(double x, double y)
        => Math.Clamp((int)(y / Cell), 0, Ny - 1) * Nx + Math.Clamp((int)(x / Cell), 0, Nx - 1);

    /// <summary>Bilinear sample of a cell-centred grid at a board position.</summary>
    public double Sample(float[] grid, double x, double y)
    {
        double fx = Math.Clamp(x / Cell - 0.5, 0, Nx - 1), fy = Math.Clamp(y / Cell - 0.5, 0, Ny - 1);
        int i = Math.Min((int)fx, Nx - 2), j = Math.Min((int)fy, Ny - 2);
        double u = fx - i, v = fy - j;
        int k = j * Nx + i;
        return (grid[k] * (1 - u) + grid[k + 1] * u) * (1 - v) + (grid[k + Nx] * (1 - u) + grid[k + Nx + 1] * u) * v;
    }

    /// <summary>Film coefficient in W/mm²K for a given air speed (natural convection and radiation at zero).</summary>
    public static double FilmCoefficient(double airflow) => (14 + 12 * Math.Pow(Math.Max(0, airflow), 0.7)) * 1e-6;

    public static double HeatsinkConductance(NodeLayout n, int mode, double airflow)
    {
        if (!n.C.HeatsinkCapable) return 0;
        return mode switch
        {
            1 => 0.045 * n.FinFactor * (1 + 0.5 * airflow),
            2 => 0.10 * n.FinFactor * (1 + 0.7 * airflow),
            3 => 0.30 * n.FinFactor * (1 + 0.12 * airflow),
            _ => 0,
        };
    }
}

/// <summary>One running simulation: board grid temperatures plus component nodes under a set of conditions.</summary>
public sealed class ThermalSim
{
    public ThermalLayout L { get; }
    public float[] T { get; }
    public float[] NodeT { get; }
    public Conditions Cond { get; private set; } = new();
    public double Time { get; set; }

    private readonly float[] _acc, _air, _src;
    private readonly double[] _gca, _decay, _power, _cap;
    private float _h;
    private int _sinceDrive = int.MaxValue;

    public ThermalSim(ThermalLayout layout)
    {
        L = layout;
        T = new float[L.N];
        NodeT = new float[L.Nodes.Length];
        _acc = new float[L.N];
        _air = new float[L.N];
        _src = new float[L.N];
        _gca = new double[L.Nodes.Length];
        _decay = new double[L.Nodes.Length];
        _power = new double[L.Nodes.Length];
        _cap = new double[L.Nodes.Length];
    }

    public void SetConditions(Conditions c)
    {
        Cond = c.Clone();
        _h = (float)ThermalLayout.FilmCoefficient(c.Airflow);
        double load = Math.Clamp(c.Load, 0, 2);
        for (int i = 0; i < L.N; i++) _src[i] = (float)(L.PassiveIdle[i] + L.PassiveLoad[i] * load);
        for (int n = 0; n < L.Nodes.Length; n++)
        {
            var nl = L.Nodes[n];
            _gca[n] = _h * nl.Surface * 1.3 + ThermalLayout.HeatsinkConductance(nl, c.Heatsink, c.Airflow);
            _cap[n] = nl.Cap + (nl.C.HeatsinkCapable ? nl.C.Area * (c.Heatsink == 0 ? 0 : c.Heatsink == 1 ? 0.006 : 0.016) : 0);
            _decay[n] = Math.Exp(-L.Dt * (nl.Gcb + _gca[n]) / _cap[n]);
        }
        _sinceDrive = int.MaxValue;
    }

    public void CopyStateFrom(ThermalSim other)
    {
        Array.Copy(other.T, T, T.Length);
        Array.Copy(other.NodeT, NodeT, NodeT.Length);
        Time = other.Time;
        _sinceDrive = int.MaxValue;
    }

    public double AirAt(int cell) => _air[cell];
    public double NodePower(int n) => _power[n];
    public double NodeAirConductance(int n) => _gca[n];

    public static double PowerOf(PcbComponent c, double load, double time, bool steady = false)
    {
        double m = 1;
        if (!steady)
        {
            double ph = time / c.Period * 2 * Math.PI + c.Phase;
            if (c.Burst)
            {
                double s = Math.Clamp((Math.Sin(ph) - 0.1) / 0.3 + 0.5, 0, 1);
                double duty = s * s * (3 - 2 * s);
                m = (1 - c.Ripple) + c.Ripple * 1.6 * duty;
            }
            else m = 1 + c.Ripple * Math.Sin(ph) + 0.25 * c.Ripple * Math.Sin(2.7 * ph + 1.3);
        }
        return c.Power * c.PowerTrim * (c.IdleFraction + (1 - c.IdleFraction) * Math.Clamp(load, 0, 2)) * m;
    }

    /// <summary>Refreshes slowly varying inputs: part power and the air temperature field with its downstream wake.</summary>
    private void UpdateDrive(bool steady)
    {
        _sinceDrive = 0;
        for (int n = 0; n < L.Nodes.Length; n++) _power[n] = PowerOf(L.Nodes[n].C, Cond.Load, Time, steady);
        float amb = (float)Cond.Ambient;
        double v = Cond.Airflow;
        float a = (float)(0.10 * v / (0.3 + v * v)), b = 0.05f;
        int nx = L.Nx;
        for (int j = 0; j < L.Ny; j++)
        {
            float rise = 0;
            int r = j * nx;
            for (int i = 0; i < nx; i++)
            {
                _air[r + i] = amb + rise;
                rise += a * (T[r + i] - amb - rise) - b * rise;
            }
        }
    }

    public void Step()
    {
        if (_sinceDrive++ >= 6) UpdateDrive(false);
        var t = T;
        var acc = _acc;
        var conv = L.ConvArea;
        int n = L.N, nx = L.Nx, ny = L.Ny;
        float h = _h;
        for (int i = 0; i < n; i++) acc[i] = conv[i] * h * (_air[i] - t[i]) + _src[i];

        var gx = L.Gx;
        for (int j = 0; j < ny; j++)
        {
            int r = j * nx, end = r + nx - 1;
            for (int k = r; k < end; k++)
            {
                float f = gx[k] * (t[k + 1] - t[k]);
                acc[k] += f;
                acc[k + 1] -= f;
            }
        }
        var gy = L.Gy;
        for (int k = 0; k < n - nx; k++)
        {
            float f = gy[k] * (t[k + nx] - t[k]);
            acc[k] += f;
            acc[k + nx] -= f;
        }

        var nodes = L.Nodes;
        for (int m = 0; m < nodes.Length; m++)
        {
            var nl = nodes[m];
            var cells = nl.Cells;
            var w = nl.W;
            double tb = 0;
            for (int k = 0; k < cells.Length; k++) tb += w[k] * t[cells[k]];
            double g = nl.Gcb + _gca[m];
            double teq = (_power[m] + nl.Gcb * tb + _gca[m] * _air[nl.CentreCell]) / g;
            double told = NodeT[m];
            double tnew = teq + (told - teq) * _decay[m];
            float q = (float)(nl.Gcb * ((told + tnew) * 0.5 - tb));
            for (int k = 0; k < cells.Length; k++) acc[cells[k]] += q * w[k];
            NodeT[m] = (float)tnew;
        }

        float dtc = (float)(L.Dt / L.CellCap);
        for (int i = 0; i < n; i++) t[i] += acc[i] * dtc;
        Time += L.Dt;
    }

    /// <summary>Jumps to the steady state for the current conditions with successive over-relaxation.</summary>
    public void SolveSteady(int sweeps)
    {
        int n = L.N, nx = L.Nx, ny = L.Ny;
        float amb = (float)Cond.Ambient;
        for (int i = 0; i < n; i++) T[i] = amb + 8;
        for (int m = 0; m < NodeT.Length; m++) NodeT[m] = amb + 12;
        var nodeG = new float[n];
        var nodeGt = new float[n];
        foreach (var nl in L.Nodes)
            for (int k = 0; k < nl.Cells.Length; k++) nodeG[nl.Cells[k]] += (float)(nl.Gcb * nl.W[k]);
        const float omega = 1.82f;
        for (int s = 0; s < sweeps; s++)
        {
            if (s % 8 == 0) UpdateDrive(true);
            Array.Clear(nodeGt);
            for (int m = 0; m < L.Nodes.Length; m++)
            {
                var nl = L.Nodes[m];
                double tb = 0;
                for (int k = 0; k < nl.Cells.Length; k++) tb += nl.W[k] * T[nl.Cells[k]];
                NodeT[m] = (float)((_power[m] + nl.Gcb * tb + _gca[m] * _air[nl.CentreCell]) / (nl.Gcb + _gca[m]));
                for (int k = 0; k < nl.Cells.Length; k++) nodeGt[nl.Cells[k]] += (float)(nl.Gcb * nl.W[k] * NodeT[m]);
            }
            for (int j = 0; j < ny; j++)
            for (int i = 0; i < nx; i++)
            {
                int k = j * nx + i;
                float c = L.ConvArea[k] * _h;
                float num = c * _air[k] + _src[k] + nodeGt[k], den = c + nodeG[k];
                if (i > 0) { num += L.Gx[k - 1] * T[k - 1]; den += L.Gx[k - 1]; }
                if (i < nx - 1) { num += L.Gx[k] * T[k + 1]; den += L.Gx[k]; }
                if (j > 0) { num += L.Gy[k - nx] * T[k - nx]; den += L.Gy[k - nx]; }
                if (j < ny - 1) { num += L.Gy[k] * T[k + nx]; den += L.Gy[k]; }
                T[k] += omega * (num / den - T[k]);
            }
        }
        _sinceDrive = int.MaxValue;
    }
}
