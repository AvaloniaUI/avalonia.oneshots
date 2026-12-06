using System;
using System.Collections.Generic;
using System.Diagnostics;
using PcbThermal.Models;

namespace PcbThermal.Simulation;

/// <summary>A display-resolution temperature field ready to be colour-mapped.</summary>
public sealed class ThermalFrame
{
    public int W { get; }
    public int H { get; }
    public double PixelsPerMm { get; }
    public float[] Field { get; }
    public float Min { get; set; }
    public float Max { get; set; }

    public ThermalFrame(int w, int h, double pixelsPerMm)
    {
        W = w;
        H = h;
        PixelsPerMm = pixelsPerMm;
        Field = new float[w * h];
    }

    public double Sample(double xmm, double ymm)
    {
        double fx = Math.Clamp(xmm * PixelsPerMm - 0.5, 0, W - 1), fy = Math.Clamp(ymm * PixelsPerMm - 0.5, 0, H - 1);
        int i = Math.Min((int)fx, W - 2), j = Math.Min((int)fy, H - 2);
        double u = fx - i, v = fy - j;
        int k = j * W + i;
        return (Field[k] * (1 - u) + Field[k + 1] * u) * (1 - v) + (Field[k + W] * (1 - u) + Field[k + W + 1] * u) * v;
    }

    public void Colorize(uint[] lut, double min, double max, int[] pixels)
    {
        float scale = (float)(255.0 / Math.Max(0.01, max - min)), lo = (float)min;
        var f = Field;
        for (int i = 0; i < f.Length; i++)
        {
            int v = (int)((f[i] - lo) * scale);
            pixels[i] = (int)lut[v < 0 ? 0 : v > 255 ? 255 : v];
        }
    }
}

/// <summary>Turns the coarse simulation grid into a smooth frame: cubic B-spline upsampling plus soft part stamps.</summary>
public sealed class FrameBuilder
{
    public const int Scale = 4;
    private readonly ThermalLayout _l;
    private readonly int _w, _h;
    private readonly int[] _ix, _iy;
    private readonly float[] _wx, _wy;
    private readonly float[] _tmp;
    private readonly int[][] _stampIdx;
    private readonly float[][] _stampW;

    public FrameBuilder(ThermalLayout l)
    {
        _l = l;
        _w = l.Nx * Scale;
        _h = l.Ny * Scale;
        (_ix, _wx) = Kernel(_w, l.Nx);
        (_iy, _wy) = Kernel(_h, l.Ny);
        _tmp = new float[_w * l.Ny];

        double ppm = Scale / l.Cell, soft = Math.Max(0.9, 2.2 / ppm);
        _stampIdx = new int[l.Nodes.Length][];
        _stampW = new float[l.Nodes.Length][];
        for (int n = 0; n < l.Nodes.Length; n++)
        {
            var b = l.Nodes[n].C.Bounds;
            var idx = new List<int>();
            var wts = new List<float>();
            int x0 = Math.Max(0, (int)((b.X - soft) * ppm)), x1 = Math.Min(_w - 1, (int)((b.Right + soft) * ppm));
            int y0 = Math.Max(0, (int)((b.Y - soft) * ppm)), y1 = Math.Min(_h - 1, (int)((b.Bottom + soft) * ppm));
            for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                double px = (x + 0.5) / ppm, py = (y + 0.5) / ppm;
                double dx = Math.Max(0, Math.Max(b.X - px, px - b.Right)), dy = Math.Max(0, Math.Max(b.Y - py, py - b.Bottom));
                double m = Math.Clamp(1 - Math.Sqrt(dx * dx + dy * dy) / soft, 0, 1);
                if (m <= 0) continue;
                idx.Add(y * _w + x);
                wts.Add((float)(m * m * (3 - 2 * m)));
            }
            _stampIdx[n] = idx.ToArray();
            _stampW[n] = wts.ToArray();
        }
    }

    public ThermalFrame CreateFrame() => new(_w, _h, Scale / _l.Cell);

    private static (int[], float[]) Kernel(int outSize, int inSize)
    {
        var idx = new int[outSize * 4];
        var w = new float[outSize * 4];
        for (int o = 0; o < outSize; o++)
        {
            double f = (o + 0.5) / Scale - 0.5;
            int i = (int)Math.Floor(f);
            double t = f - i, t2 = t * t, t3 = t2 * t;
            double[] k = [(1 - 3 * t + 3 * t2 - t3) / 6, (4 - 6 * t2 + 3 * t3) / 6, (1 + 3 * t + 3 * t2 - 3 * t3) / 6, t3 / 6];
            for (int q = 0; q < 4; q++)
            {
                idx[o * 4 + q] = Math.Clamp(i - 1 + q, 0, inSize - 1);
                w[o * 4 + q] = (float)k[q];
            }
        }
        return (idx, w);
    }

    public void Build(float[] grid, float[] nodeT, ThermalFrame frame)
    {
        int nx = _l.Nx, ny = _l.Ny, w = _w, h = _h;
        var tmp = _tmp;
        for (int j = 0; j < ny; j++)
        {
            int r = j * nx, o = j * w;
            for (int x = 0; x < w; x++)
            {
                int q = x * 4;
                tmp[o + x] = grid[r + _ix[q]] * _wx[q] + grid[r + _ix[q + 1]] * _wx[q + 1]
                    + grid[r + _ix[q + 2]] * _wx[q + 2] + grid[r + _ix[q + 3]] * _wx[q + 3];
            }
        }
        var f = frame.Field;
        for (int y = 0; y < h; y++)
        {
            int q = y * 4, o = y * w;
            int r0 = _iy[q] * w, r1 = _iy[q + 1] * w, r2 = _iy[q + 2] * w, r3 = _iy[q + 3] * w;
            float w0 = _wy[q], w1 = _wy[q + 1], w2 = _wy[q + 2], w3 = _wy[q + 3];
            for (int x = 0; x < w; x++)
                f[o + x] = tmp[r0 + x] * w0 + tmp[r1 + x] * w1 + tmp[r2 + x] * w2 + tmp[r3 + x] * w3;
        }
        var nodes = _l.Nodes;
        for (int n = 0; n < nodes.Length; n++)
        {
            var nl = nodes[n];
            double tb = 0;
            for (int k = 0; k < nl.Cells.Length; k++) tb += nl.W[k] * grid[nl.Cells[k]];
            float d = (float)(nodeT[n] - tb);
            var idx = _stampIdx[n];
            var wt = _stampW[n];
            for (int k = 0; k < idx.Length; k++) f[idx[k]] += d * wt[k];
        }
        float min = float.MaxValue, max = float.MinValue;
        for (int i = 0; i < f.Length; i++)
        {
            float v = f[i];
            if (v < min) min = v;
            if (v > max) max = v;
        }
        frame.Min = min;
        frame.Max = max;
    }
}

public sealed class Snapshot
{
    public double Time;
    public ushort[] GridA = [];
    public float[] NodeA = [];
    public ushort[]? GridB;
    public float[]? NodeB;
}

/// <summary>Owns the two simulated operating conditions, their display frames and the recorded history.</summary>
public sealed class ThermalEngine
{
    public const double SnapshotInterval = 2.0;
    public const int Capacity = 600;

    public BoardDesign Design { get; }
    public ThermalLayout Layout { get; }
    public ThermalSim A { get; }
    public ThermalSim B { get; }
    public bool Compare { get; private set; }
    public List<Snapshot> History { get; } = [];
    public ThermalFrame FrameA { get; }
    public ThermalFrame FrameB { get; }
    public ThermalFrame FrameDelta { get; }
    public double DeltaRange { get; private set; } = 5;

    // The state the frames were last built from: live arrays, or a decoded snapshot while reviewing.
    public float[] ViewGridA { get; private set; }
    public float[] ViewNodeA { get; private set; }
    public float[] ViewGridB { get; private set; }
    public float[] ViewNodeB { get; private set; }
    public double ViewTime { get; private set; }

    private readonly FrameBuilder _builder;
    private readonly float[] _scratchA, _scratchB;
    private double _nextSnapshot;
    private double _debt;

    public ThermalEngine(BoardDesign design)
    {
        Design = design;
        Layout = new ThermalLayout(design);
        A = new ThermalSim(Layout);
        B = new ThermalSim(Layout);
        _builder = new FrameBuilder(Layout);
        FrameA = _builder.CreateFrame();
        FrameB = _builder.CreateFrame();
        FrameDelta = _builder.CreateFrame();
        _scratchA = new float[Layout.N];
        _scratchB = new float[Layout.N];
        ViewGridA = A.T;
        ViewNodeA = A.NodeT;
        ViewGridB = B.T;
        ViewNodeB = B.NodeT;

        // Power-on transient: settle at half load, then run the first minute so the history is not empty.
        var warm = design.DefaultA.Clone();
        warm.Load *= 0.5;
        A.SetConditions(warm);
        A.SolveSteady(240);
        A.SetConditions(design.DefaultA);
        B.SetConditions(design.DefaultB);
        B.CopyStateFrom(A);
        Run(60);
        BuildFrames(-1);
    }

    public double SimTime => A.Time;

    public void SetCompare(bool on)
    {
        // Condition B starts settled at its own operating point so the difference is readable straight away;
        // later edits to either condition play out as transients.
        if (on && !Compare)
        {
            B.SolveSteady(240);
            B.Time = A.Time;
        }
        Compare = on;
    }

    private void Run(double seconds)
    {
        double end = A.Time + seconds;
        while (A.Time < end) StepOnce();
    }

    private void StepOnce()
    {
        A.Step();
        if (Compare) B.Step();
        if (A.Time >= _nextSnapshot)
        {
            _nextSnapshot = Math.Floor(A.Time / SnapshotInterval + 1) * SnapshotInterval;
            Record();
        }
    }

    private void Record()
    {
        var s = new Snapshot { Time = A.Time, GridA = Encode(A.T), NodeA = (float[])A.NodeT.Clone() };
        if (Compare)
        {
            s.GridB = Encode(B.T);
            s.NodeB = (float[])B.NodeT.Clone();
        }
        History.Add(s);
        if (History.Count > Capacity) History.RemoveAt(0);
    }

    private static ushort[] Encode(float[] t)
    {
        var q = new ushort[t.Length];
        for (int i = 0; i < t.Length; i++) q[i] = (ushort)Math.Clamp((t[i] + 40) * 200, 0, 65535);
        return q;
    }

    private static void Decode(ushort[] q, float[] t)
    {
        for (int i = 0; i < q.Length; i++) t[i] = q[i] / 200f - 40;
    }

    /// <summary>Advances simulated time, giving up early if the frame budget is spent (slow devices fall behind gracefully).</summary>
    public void Advance(double simSeconds, double budgetMs)
    {
        _debt = Math.Min(_debt + simSeconds, 2.0);
        var sw = Stopwatch.StartNew();
        int steps = 0;
        while (_debt >= Layout.Dt)
        {
            StepOnce();
            _debt -= Layout.Dt;
            if ((++steps & 7) == 0 && sw.Elapsed.TotalMilliseconds > budgetMs)
            {
                _debt = Math.Min(_debt, 0.25);
                break;
            }
        }
    }

    public void BuildFrames(int reviewIndex)
    {
        if (reviewIndex >= 0 && reviewIndex < History.Count)
        {
            var s = History[reviewIndex];
            Decode(s.GridA, _scratchA);
            ViewGridA = _scratchA;
            ViewNodeA = s.NodeA;
            if (s.GridB != null && s.NodeB != null)
            {
                Decode(s.GridB, _scratchB);
                ViewGridB = _scratchB;
                ViewNodeB = s.NodeB;
            }
            else
            {
                ViewGridB = ViewGridA;
                ViewNodeB = ViewNodeA;
            }
            ViewTime = s.Time;
        }
        else
        {
            ViewGridA = A.T;
            ViewNodeA = A.NodeT;
            ViewGridB = B.T;
            ViewNodeB = B.NodeT;
            ViewTime = A.Time;
        }
        _builder.Build(ViewGridA, ViewNodeA, FrameA);
        if (!Compare) return;
        _builder.Build(ViewGridB, ViewNodeB, FrameB);
        var a = FrameA.Field;
        var b = FrameB.Field;
        var d = FrameDelta.Field;
        float min = 0, max = 0;
        for (int i = 0; i < d.Length; i++)
        {
            float v = b[i] - a[i];
            d[i] = v;
            if (v < min) min = v;
            if (v > max) max = v;
        }
        FrameDelta.Min = min;
        FrameDelta.Max = max;
        double want = NiceCeiling(Math.Max(2, Math.Max(-min, max)));
        DeltaRange = want > DeltaRange || want < DeltaRange * 0.6 ? want : DeltaRange;
    }

    private static double NiceCeiling(double v)
    {
        double p = Math.Pow(10, Math.Floor(Math.Log10(v)));
        double m = v / p;
        return (m <= 1 ? 1 : m <= 1.5 ? 1.5 : m <= 2 ? 2 : m <= 3 ? 3 : m <= 4 ? 4 : m <= 5 ? 5 : m <= 7.5 ? 7.5 : 10) * p;
    }

    // ---- per-component queries against the viewed state -----------------------------------

    public double BoardTempAt(PcbComponent c, bool b = false)
        => Layout.Sample(b ? ViewGridB : ViewGridA, c.X, c.Y);

    public double TempOf(PcbComponent c, bool b = false)
    {
        int n = Layout.NodeOf[c.Index];
        if (n >= 0) return (b ? ViewNodeB : ViewNodeA)[n];
        var sim = b ? B : A;
        return BoardTempAt(c, b) + ThermalSim.PowerOf(c, sim.Cond.Load, 0, true) * c.ThetaJB;
    }

    public double PowerOf(PcbComponent c, bool b = false)
    {
        var sim = b ? B : A;
        int n = Layout.NodeOf[c.Index];
        return n >= 0 ? sim.NodePower(n) : ThermalSim.PowerOf(c, sim.Cond.Load, 0, true);
    }

    /// <summary>Watts leaving the part into the board and straight into the air.</summary>
    public (double Board, double Air) HeatSplit(PcbComponent c)
    {
        int n = Layout.NodeOf[c.Index];
        double tc = TempOf(c), tb = BoardTempAt(c);
        if (n < 0)
        {
            double p = PowerOf(c);
            double air = Math.Max(0, ThermalLayout.FilmCoefficient(A.Cond.Airflow) * (c.Area + 2 * (c.W + c.H) * c.BodyHeight) * (tc - A.Cond.Ambient));
            air = Math.Min(air, p * 0.6);
            return (Math.Max(0, p - air), air);
        }
        var nl = Layout.Nodes[n];
        double tbAvg = 0;
        for (int k = 0; k < nl.Cells.Length; k++) tbAvg += nl.W[k] * ViewGridA[nl.Cells[k]];
        return (nl.Gcb * (tc - tbAvg), A.NodeAirConductance(n) * (tc - A.AirAt(nl.CentreCell)));
    }

    public double HistoryTemp(Snapshot s, PcbComponent c, bool b = false)
    {
        int n = Layout.NodeOf[c.Index];
        var nodes = b ? s.NodeB : s.NodeA;
        if (n >= 0 && nodes != null) return nodes[n];
        return HistoryBoardTemp(s, c, b) + ThermalSim.PowerOf(c, (b ? B : A).Cond.Load, 0, true) * c.ThetaJB;
    }

    public double HistoryBoardTemp(Snapshot s, PcbComponent c, bool b = false)
    {
        var g = (b ? s.GridB : s.GridA) ?? s.GridA;
        return g[Layout.CellAt(c.X, c.Y)] / 200.0 - 40;
    }
}
