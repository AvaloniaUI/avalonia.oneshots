using System;
using System.Collections.Generic;
using System.Text;

namespace Taktwerk.Sim;

public enum OpKind
{
    Facing,
    Roughing,
    RestRoughing,
    Drilling,
    Tapping,
    Contouring,
    Finishing,
    Engraving,
    Chamfering,
    Inspection
}

public enum MoveKind : byte
{
    Rapid,
    Cut,
    Plunge,
    Probe,
    ToolChange,
    Dwell
}

/// <summary>One straight tool movement (one G-code block) with its place on the programme clock.</summary>
public struct Move
{
    public Vec3 A, B;
    public MoveKind Kind;
    public float Feed;
    public short Op;
    public byte Tool;
    public int Line;
    public double T0, T1;
    public float Removed;

    public readonly bool IsCutting => Kind is MoveKind.Cut or MoveKind.Plunge;
}

public sealed class Hole
{
    public double X { get; }
    public double Y { get; }
    public double Dia { get; }
    public double ZTop { get; }
    public double ZBottom { get; }

    public Hole(double x, double y, double dia, double zTop, double zBottom)
    {
        X = x;
        Y = y;
        Dia = dia;
        ZTop = zTop;
        ZBottom = zBottom;
    }
}

public sealed class Operation
{
    public int Index { get; init; }
    public int Number { get; init; }
    public OpKind Kind { get; init; }
    public string Title { get; init; } = "";
    public ToolDef Tool { get; init; } = ToolLibrary.All[0];
    public int Rpm { get; init; }
    public double Feed { get; init; }
    public bool Coolant { get; init; }
    public int FirstMove { get; set; }
    public int EndMove { get; set; }
    public int FirstLine { get; set; }
    public int EndLine { get; set; }
    public double T0 { get; set; }
    public double T1 { get; set; }
    public double CutSeconds { get; set; }

    /// <summary>Workpiece state at the start of the operation, used to scrub backwards cheaply.</summary>
    public float[] KeyH { get; set; } = Array.Empty<float>();

    public byte[] KeyTag { get; set; } = Array.Empty<byte>();

    /// <summary>Top view of the workpiece after the operation, BGRA.</summary>
    public byte[] Thumb { get; set; } = Array.Empty<byte>();

    public double Duration => T1 - T0;

    public string Stage => Kind switch
    {
        OpKind.Facing => "FACING",
        OpKind.Roughing => "ROUGHING",
        OpKind.RestRoughing => "ROUGHING",
        OpKind.Drilling => "DRILLING",
        OpKind.Tapping => "TAPPING",
        OpKind.Contouring => "CONTOURING",
        OpKind.Finishing => "FINISHING",
        OpKind.Engraving => "FINISHING",
        OpKind.Chamfering => "FINISHING",
        _ => "INSPECTION"
    };
}

/// <summary>A run of consecutive moves of one kind inside one operation, drawn as one polyline.</summary>
public readonly struct PathRun
{
    public readonly int A, B, Op;
    public readonly bool Rapid;

    public PathRun(int a, int b, int op, bool rapid)
    {
        A = a;
        B = b;
        Op = op;
        Rapid = rapid;
    }
}

public sealed class Programme
{
    public const int ThumbW = 96, ThumbH = 64;

    public Move[] Moves { get; init; } = Array.Empty<Move>();
    public Operation[] Ops { get; init; } = Array.Empty<Operation>();
    public string[] Lines { get; init; } = Array.Empty<string>();
    public int[] LineOp { get; init; } = Array.Empty<int>();
    public int[] LineMove { get; init; } = Array.Empty<int>();
    public PathRun[] Runs { get; init; } = Array.Empty<PathRun>();
    public double Total { get; init; }
    public int InitialTool { get; init; }
    public float[] FinalH { get; init; } = Array.Empty<float>();
    public byte[] FinalTag { get; init; } = Array.Empty<byte>();

    /// <summary>The finished part including holes. Cutting never goes below it, so the displayed part stays crisp.</summary>
    public float[] Limit { get; init; } = Array.Empty<float>();

    public static bool Clamped(OpKind k) => k is not (OpKind.Engraving or OpKind.Chamfering);

    public static bool Flatten(OpKind k, ToolDef t) => Clamped(k) && t.Kind == ToolKind.BallNose;

    public int FindMove(double t)
    {
        int lo = 0, hi = Moves.Length - 1;
        while (lo < hi)
        {
            int mid = (lo + hi) >> 1;
            if (Moves[mid].T1 <= t) lo = mid + 1;
            else hi = mid;
        }

        return lo;
    }

    public int FindOp(double t)
    {
        for (int i = Ops.Length - 1; i >= 0; i--)
            if (t >= Ops[i].T0)
                return i;
        return 0;
    }
}

/// <summary>
/// A deliberately small CAM layer. Projects describe a target surface; these strategies turn it
/// into illustrative tool paths and stamp them into a work field so later passes know what is left.
/// </summary>
public sealed class CamBuilder
{
    public const double ZClear = 5;
    public const double ZHome = 150;
    public const double RapidFeed = 20000;
    public const double AtcX = -152;
    public const double AtcY = 72;
    public const double NoseZAtc = 300;

    private readonly ProjectDef _p;
    private readonly HeightField _work;
    private readonly float[] _target;
    private readonly float[] _limit;
    private readonly List<Move> _moves = new(16384);
    private readonly List<string> _lines = new(16384);
    private readonly List<int> _lineOp = new(16384);
    private readonly List<int> _lineMove = new(16384);
    private readonly List<Operation> _ops = new();
    private readonly StringBuilder _sb = new();

    private Vec3 _pos = new(0, 40, ZHome);
    private double _t;
    private ToolDef _tool = ToolLibrary.T(12);
    private Operation? _op;
    private string _modal = "";
    private double _lastF = -1;
    private double _feed = 1000;

    public CamBuilder(ProjectDef p)
    {
        _p = p;
        _work = new HeightField(p.SizeX, p.SizeY, 1.0, -(p.SizeZ - p.Grip) + 0.5);
        _target = new float[_work.Nx * _work.Ny];
        for (int j = 0; j < _work.Ny; j++)
        for (int i = 0; i < _work.Nx; i++)
            _target[j * _work.Nx + i] = (float)p.Target(_work.XAt(i), _work.YAt(j));

        _limit = (float[])_target.Clone();
        foreach (var h in p.Holes)
        {
            float bottom = (float)Math.Max(h.ZBottom, _work.MinZ);
            for (int j = 0; j < _work.Ny; j++)
            for (int i = 0; i < _work.Nx; i++)
            {
                double dx = _work.XAt(i) - h.X, dy = _work.YAt(j) - h.Y;
                if (dx * dx + dy * dy <= h.Dia * h.Dia / 4 && _limit[j * _work.Nx + i] > bottom)
                    _limit[j * _work.Nx + i] = bottom;
            }
        }

        Line("%");
        Line($"O{p.ProgrammeNo} ({p.Name})");
        Line("(TAKTWERK TX-500 · SIMULATION POST)");
        Line("(ILLUSTRATIVE TOOL PATHS - NOT FOR MACHINE USE)");
        Line($"(MATERIAL {p.MaterialName})");
        Line($"(STOCK {Geo.Num(p.SizeX)} X {Geo.Num(p.SizeY)} X {Geo.Num(p.SizeZ)})");
        Line("G21 G17 G40 G49 G80 G90");
        Line("G54");
    }

    public ProjectDef Project => _p;
    public HeightField Work => _work;
    public double TargetAt(double x, double y)
    {
        int i = (int)Math.Round((x - _work.X0) / _work.Cell);
        int j = (int)Math.Round((y - _work.Y0) / _work.Cell);
        if (i < 0 || j < 0 || i >= _work.Nx || j >= _work.Ny) return _p.Floor;
        return _target[j * _work.Nx + i];
    }

    // ---------------------------------------------------------------- operations

    public void Op(int number, OpKind kind, string title, int toolNo, int rpm, double feed, bool coolant = true)
    {
        CloseOp();
        var tool = ToolLibrary.T(toolNo);
        var op = new Operation
        {
            Index = _ops.Count, Number = number, Kind = kind, Title = title, Tool = tool, Rpm = rpm,
            Feed = Math.Round(feed * _p.FeedFactor / 10) * 10, Coolant = coolant,
            FirstMove = _moves.Count, FirstLine = _lines.Count, T0 = _t,
            KeyH = (float[])_work.H.Clone(), KeyTag = (byte[])_work.Tag.Clone()
        };
        _ops.Add(op);
        _op = op;
        _feed = op.Feed;

        Line("");
        Line($"N{number} (OP {number} · {title})");
        Line($"({tool.Label} {tool.Name})");

        if (tool.Number != _tool.Number)
        {
            Emit(_pos.WithZ(Math.Max(_pos.Z, ZHome)), MoveKind.Rapid, RapidFeed);
            Emit(new Vec3(AtcX, AtcY, _pos.Z), MoveKind.Rapid, RapidFeed);
            Emit(new Vec3(AtcX, AtcY, NoseZAtc - ToolLibrary.Gauge(_tool)), MoveKind.Rapid, RapidFeed);
            var after = new Vec3(AtcX, AtcY, NoseZAtc - ToolLibrary.Gauge(tool));
            int line = Line($"T{tool.Number} M6", _moves.Count);
            _moves.Add(new Move
            {
                A = _pos, B = after, Kind = MoveKind.ToolChange, Op = (short)op.Index, Tool = (byte)tool.Number,
                Line = line, T0 = _t, T1 = _t + 7.5
            });
            _t += 7.5;
            _pos = after;
            _tool = tool;
        }

        if (rpm > 0) Fixed(MoveKind.Dwell, 1.4, $"S{rpm} M3");
        Line(coolant ? $"G43 H{tool.Number} M8" : $"G43 H{tool.Number}");
        _modal = "";
        _lastF = -1;
    }

    private void CloseOp()
    {
        if (_op == null) return;
        if (_op.Rpm > 0) Line(_op.Coolant ? "M9" : "M5");
        _op.EndMove = _moves.Count;
        _op.EndLine = _lines.Count;
        _op.T1 = _t;
        double cut = 0;
        for (int i = _op.FirstMove; i < _op.EndMove; i++)
            if (_moves[i].IsCutting)
                cut += _moves[i].T1 - _moves[i].T0;
        _op.CutSeconds = cut;
        _op.Thumb = Preview.Render(_work, _p.Look, _p.Floor, Programme.ThumbW, Programme.ThumbH);
    }

    public Programme Finish()
    {
        Emit(_pos.WithZ(ZHome), MoveKind.Rapid, RapidFeed);
        Emit(new Vec3(0, 40, ZHome), MoveKind.Rapid, RapidFeed);
        CloseOp();
        Line("");
        Line("M5");
        Line("G91 G28 Z0.");
        Line("G90");
        Line("M30");
        Line("%");

        var moves = _moves.ToArray();
        var runs = new List<PathRun>();
        int start = -1, cls = -1, opIdx = -1;
        for (int i = 0; i <= moves.Length; i++)
        {
            int c = -1, o = -1;
            if (i < moves.Length)
            {
                c = moves[i].Kind switch
                {
                    MoveKind.Rapid => 1,
                    MoveKind.Cut or MoveKind.Plunge or MoveKind.Probe => 0,
                    _ => -1
                };
                o = moves[i].Op;
            }

            if (c != cls || o != opIdx)
            {
                if (cls >= 0 && start >= 0) runs.Add(new PathRun(start, i - 1, opIdx, cls == 1));
                start = i;
                cls = c;
                opIdx = o;
            }
        }

        return new Programme
        {
            Moves = moves, Ops = _ops.ToArray(), Lines = _lines.ToArray(), LineOp = _lineOp.ToArray(),
            LineMove = _lineMove.ToArray(), Runs = runs.ToArray(), Total = _t, InitialTool = 12,
            FinalH = (float[])_work.H.Clone(), FinalTag = (byte[])_work.Tag.Clone(), Limit = _limit
        };
    }

    // ---------------------------------------------------------------- strategies

    /// <summary>Zigzag across the whole top face at one depth.</summary>
    public void Face(double z, double stepOver)
    {
        double r = _tool.Radius;
        double x0 = -_p.SizeX / 2 - r - 3, x1 = _p.SizeX / 2 + r + 3;
        double span = _p.SizeY - r * 0.6;
        int rows = Math.Max(2, (int)Math.Ceiling(span / stepOver) + 1);
        for (int k = 0; k < rows; k++)
        {
            double y = -span / 2 + span * k / (rows - 1);
            bool fwd = k % 2 == 0;
            var a = new Vec3(fwd ? x0 : x1, y, z);
            var b = new Vec3(fwd ? x1 : x0, y, z);
            if (k == 0) Link(a, z + 2, _feed * 0.4);
            else Emit(a, MoveKind.Cut, _feed);
            Emit(b, MoveKind.Cut, _feed);
        }
    }

    /// <summary>Z level raster roughing that only cuts where the work field still holds material.</summary>
    public void RoughRaster(double stepDown, double stepOver, double allow, double lateral)
    {
        double r = _tool.Radius;
        double x0 = -_p.SizeX / 2 - r * 0.6, x1 = _p.SizeX / 2 + r * 0.6;
        int ns = (int)Math.Ceiling(x1 - x0) + 1;
        double dx = (x1 - x0) / (ns - 1);
        double spanY = _p.SizeY + r * 0.6;
        int rows = Math.Max(2, (int)Math.Ceiling(spanY / stepOver) + 1);
        var dz = new double[rows][];
        for (int k = 0; k < rows; k++)
        {
            double y = -spanY / 2 + spanY * k / (rows - 1);
            var row = new double[ns];
            for (int i = 0; i < ns; i++)
            {
                double d = Drop(x0 + i * dx, y, lateral);
                row[i] = d <= _p.Floor + 1e-6 ? d : d + allow;
            }

            dz[k] = row;
        }

        double bottom = _p.Floor;
        int levels = (int)Math.Ceiling(-bottom / stepDown);
        var pts = new List<Vec3>();
        var cut = new bool[ns];
        for (int l = 1; l <= levels; l++)
        {
            double level = Math.Max(bottom, -l * stepDown);
            double prev = -(l - 1) * stepDown;
            for (int kk = 0; kk < rows; kk++)
            {
                int k = l % 2 == 1 ? kk : rows - 1 - kk;
                double y = -spanY / 2 + spanY * k / (rows - 1);
                var row = dz[k];
                for (int i = 0; i < ns; i++)
                {
                    double zt = Math.Max(level, row[i]);
                    cut[i] = zt < prev - 0.05 && HasStock(x0 + i * dx, y, r, zt);
                }

                bool fwd = kk % 2 == 0;
                int iStart = fwd ? 0 : ns - 1, iEnd = fwd ? ns : -1, step = fwd ? 1 : -1;
                int i0 = -1;
                for (int i = iStart; ; i += step)
                {
                    bool on = i != iEnd && cut[i];
                    if (on && i0 < 0) i0 = i;
                    if (!on && i0 >= 0)
                    {
                        int i1 = i - step;
                        if (Math.Abs(i1 - i0) >= 2)
                        {
                            pts.Clear();
                            for (int q = i0; ; q += step)
                            {
                                pts.Add(new Vec3(x0 + q * dx, y, Math.Max(level, row[q])));
                                if (q == i1) break;
                            }

                            Stairs(pts);
                            Simplify(pts, 0.03);
                            Link(pts[0], prev + 1.0, _feed * 0.35);
                            FeedPath(pts);
                        }

                        i0 = -1;
                    }

                    if (i == iEnd) break;
                }
            }
        }
    }

    /// <summary>Parallel finishing passes along X, then a rest pass along Y for the walls the first one could not reach.</summary>
    public void FinishRaster(double stepOver)
    {
        RasterPass(false, stepOver, false);
        RasterPass(true, 1, true);
        RasterPass(false, 1, true);
    }

    /// <summary>
    /// One family of parallel passes that follow the target surface with the tool profile.
    /// A rest pass only cuts where the work field still holds material above the target.
    /// </summary>
    private void RasterPass(bool alongY, double stepOver, bool restOnly)
    {
        double r = _tool.Radius;
        double halfU = (alongY ? _p.SizeY : _p.SizeX) / 2 + 1;
        double halfV = (alongY ? _p.SizeX : _p.SizeY) / 2;
        int ns = (int)Math.Round(2 * halfU) + 1;
        // Rest rows sit half a cell off the grid so every cell beside a wall has a row that reaches it.
        int rows = restOnly ? (int)Math.Round(2 * halfV) : Math.Max(2, (int)Math.Ceiling(2 * halfV / stepOver) + 1);
        var pts = new List<Vec3>();
        var z = new double[ns];
        var near = new bool[ns];
        var on = new bool[ns];
        bool first = true;
        for (int k = 0; k < rows; k++)
        {
            double v = restOnly ? -halfV + 0.5 + k : -halfV + 2 * halfV * k / (rows - 1);
            for (int i = 0; i < ns; i++)
            {
                double u = -halfU + i;
                double x = alongY ? v : u, y = alongY ? u : v;
                near[i] = _p.Sd(x, y) < r + 1.5;
                z[i] = near[i] ? Drop(x, y, 0) : _p.Floor;
                on[i] = near[i] && (!restOnly || Remaining(x, y, z[i]));
            }

            if (restOnly)
            {
                bool prev = false;
                for (int i = 0; i < ns; i++)
                {
                    bool cur = on[i];
                    if (!cur && near[i] && (prev || (i + 1 < ns && on[i + 1]))) on[i] = true;
                    prev = cur;
                }
            }

            bool fwd = k % 2 == 0;
            int iStart = fwd ? 0 : ns - 1, iEnd = fwd ? ns : -1, step = fwd ? 1 : -1;
            int i0 = -1;
            for (int i = iStart; ; i += step)
            {
                bool cut = i != iEnd && on[i];
                if (cut && i0 < 0) i0 = i;
                if (!cut && i0 >= 0)
                {
                    int i1 = i - step;
                    if (Math.Abs(i1 - i0) >= (restOnly ? 1 : 2))
                    {
                        pts.Clear();
                        for (int q = i0; ; q += step)
                        {
                            double u = -halfU + q;
                            pts.Add(alongY ? new Vec3(v, u, z[q]) : new Vec3(u, v, z[q]));
                            if (q == i1) break;
                        }

                        Stairs(pts);
                        Simplify(pts, 0.02);
                        double gap = Math.Sqrt(Sq(pts[0].X - _pos.X) + Sq(pts[0].Y - _pos.Y));
                        if (first || restOnly || gap > stepOver * 3) Link(pts[0], pts[0].Z + 2, _feed * 0.4);
                        else Emit(pts[0], MoveKind.Cut, _feed);
                        first = false;
                        FeedPath(pts);
                    }

                    i0 = -1;
                }

                if (i == iEnd) break;
            }
        }
    }

    /// <summary>Concentric finishing passes stepping inwards, for turned looking parts.</summary>
    public void FinishConcentric(double cx, double cy, double rOuter, double rInner, double step)
    {
        var pts = new List<Vec3>();
        bool first = true;
        int ring = 0;
        for (double rad = rOuter; rad >= rInner - 1e-6; rad -= step, ring++)
        {
            int n = (int)Math.Clamp(2 * Math.PI * rad / 1.1, 20, 420);
            double phase = ring * 0.37;
            pts.Clear();
            for (int k = 0; k <= n; k++)
            {
                double a = phase + 2 * Math.PI * k / n;
                double x = cx + rad * Math.Cos(a), y = cy + rad * Math.Sin(a);
                pts.Add(new Vec3(x, y, Drop(x, y, 0)));
            }

            Stairs(pts);
            Simplify(pts, 0.02);
            if (first) Link(pts[0], pts[0].Z + 2, _feed * 0.4);
            else Emit(pts[0], MoveKind.Cut, _feed);
            first = false;
            FeedPath(pts);
        }

        RasterPass(false, 1, true);
        RasterPass(true, 1, true);
    }

    /// <summary>Follows the part outline at several depths.</summary>
    public void Contour(double[] depths)
    {
        var outline = Outline(_tool.Radius - 0.25, 540);
        var pts = new List<Vec3>();
        foreach (double depth in depths)
        {
            pts.Clear();
            foreach (var (x, y) in outline) pts.Add(new Vec3(x, y, depth));
            pts.Add(pts[0]);
            Simplify(pts, 0.02);
            Link(pts[0], pts[0].Z + 3, _feed * 0.35);
            FeedPath(pts);
        }
    }

    /// <summary>Breaks the top edge of the outline with a 90° tool.</summary>
    public void ChamferOutline(double depth)
    {
        var path = Outline(0.4, 540);
        var inner = Outline(-2.2, 540);
        var pts = new List<Vec3>();
        for (int k = 0; k < path.Count; k++)
        {
            double top = TargetAt(inner[k].X, inner[k].Y);
            pts.Add(new Vec3(path[k].X, path[k].Y, top - depth));
        }

        pts.Add(pts[0]);
        Simplify(pts, 0.02);
        Link(pts[0], pts[0].Z + 3, _feed * 0.35);
        FeedPath(pts);
    }

    public void Drill(IEnumerable<Hole> holes, double peck)
    {
        foreach (var h in holes)
        {
            RapidAbove(h.X, h.Y);
            Emit(new Vec3(h.X, h.Y, h.ZTop + 2), MoveKind.Rapid, RapidFeed);
            double z = h.ZTop;
            while (z > h.ZBottom + 1e-6)
            {
                double z2 = Math.Max(h.ZBottom, z - peck);
                Emit(new Vec3(h.X, h.Y, z2), MoveKind.Cut, _feed);
                if (z2 > h.ZBottom + 1e-6)
                {
                    Emit(new Vec3(h.X, h.Y, h.ZTop + 2), MoveKind.Rapid, RapidFeed);
                    Emit(new Vec3(h.X, h.Y, z2 + 0.5), MoveKind.Rapid, RapidFeed);
                }

                z = z2;
            }

            Emit(new Vec3(h.X, h.Y, ZClear), MoveKind.Rapid, RapidFeed);
        }
    }

    public void Tap(IEnumerable<Hole> holes, double depth)
    {
        foreach (var h in holes)
        {
            RapidAbove(h.X, h.Y);
            Emit(new Vec3(h.X, h.Y, h.ZTop + 3), MoveKind.Rapid, RapidFeed);
            Emit(new Vec3(h.X, h.Y, h.ZTop - depth), MoveKind.Cut, _feed);
            Emit(new Vec3(h.X, h.Y, h.ZTop + 3), MoveKind.Cut, _feed);
            Emit(new Vec3(h.X, h.Y, ZClear), MoveKind.Rapid, RapidFeed);
        }
    }

    /// <summary>Cuts shallow decorative curves that ride on the finished surface.</summary>
    public void Engrave(IEnumerable<List<(double X, double Y)>> curves, double depth)
    {
        var pts = new List<Vec3>();
        foreach (var curve in curves)
        {
            pts.Clear();
            foreach (var (x, y) in curve) pts.Add(new Vec3(x, y, TargetAt(x, y) - depth));
            Simplify(pts, 0.02);
            Link(pts[0], pts[0].Z + 2, _feed * 0.4);
            FeedPath(pts);
        }
    }

    /// <summary>Touches the surface from above at each point.</summary>
    public void ProbePoints(IEnumerable<(double X, double Y)> points)
    {
        foreach (var (x, y) in points)
        {
            double z = _work.Sample(x, y);
            double zc = ZClear + 5;
            if (_pos.Z < zc) Emit(_pos.WithZ(zc), MoveKind.Rapid, RapidFeed);
            Emit(new Vec3(x, y, _pos.Z), MoveKind.Rapid, RapidFeed);
            Emit(new Vec3(x, y, z + 4), MoveKind.Rapid, RapidFeed);
            Emit(new Vec3(x, y, z), MoveKind.Probe, 260);
            Fixed(MoveKind.Dwell, 0.35, "G4 P0.35");
            _modal = "";
            Emit(new Vec3(x, y, zc), MoveKind.Rapid, RapidFeed);
        }
    }

    // ---------------------------------------------------------------- helpers

    private static double Sq(double v) => v * v;

    /// <summary>Lowest tip height at (x, y) that keeps the tool clear of the target surface.</summary>
    private double Drop(double x, double y, double lateral)
    {
        double r = _tool.Radius, reach = r + lateral, reach2 = reach * reach;
        bool flat = _tool.Kind is not ToolKind.BallNose;
        int i0 = (int)Math.Ceiling((x - reach - _work.X0) / _work.Cell);
        int i1 = (int)Math.Floor((x + reach - _work.X0) / _work.Cell);
        int j0 = (int)Math.Ceiling((y - reach - _work.Y0) / _work.Cell);
        int j1 = (int)Math.Floor((y + reach - _work.Y0) / _work.Cell);
        if (i0 < 0) i0 = 0;
        if (j0 < 0) j0 = 0;
        if (i1 > _work.Nx - 1) i1 = _work.Nx - 1;
        if (j1 > _work.Ny - 1) j1 = _work.Ny - 1;
        double best = _p.Floor;
        for (int j = j0; j <= j1; j++)
        {
            double dy = _work.Y0 + j * _work.Cell - y;
            int row = j * _work.Nx;
            for (int i = i0; i <= i1; i++)
            {
                double ddx = _work.X0 + i * _work.Cell - x;
                double d2 = ddx * ddx + dy * dy;
                if (d2 > reach2) continue;
                double v = _target[row + i];
                if (!flat) v -= _tool.Profile(Math.Max(0, Math.Sqrt(d2) - lateral));
                if (v > best) best = v;
            }
        }

        return best;
    }

    /// <summary>True when the tool at this position would still remove material above the finished part.</summary>
    private bool Remaining(double x, double y, double z)
    {
        double r = _tool.Radius, r2 = r * r;
        int i0 = Math.Max(0, (int)Math.Ceiling((x - r - _work.X0) / _work.Cell));
        int i1 = Math.Min(_work.Nx - 1, (int)Math.Floor((x + r - _work.X0) / _work.Cell));
        int j0 = Math.Max(0, (int)Math.Ceiling((y - r - _work.Y0) / _work.Cell));
        int j1 = Math.Min(_work.Ny - 1, (int)Math.Floor((y + r - _work.Y0) / _work.Cell));
        for (int j = j0; j <= j1; j++)
        {
            double dy = _work.Y0 + j * _work.Cell - y;
            int row = j * _work.Nx;
            for (int i = i0; i <= i1; i++)
            {
                double ddx = _work.X0 + i * _work.Cell - x;
                double d2 = ddx * ddx + dy * dy;
                if (d2 > r2) continue;
                double lim = Math.Max(z, _limit[row + i]);
                if (_work.H[row + i] > lim + 0.15) return true;
            }
        }

        return false;
    }

    /// <summary>Turns steep steps between neighbouring samples into a vertical move, the way a tool climbs a wall.</summary>
    private static void Stairs(List<Vec3> pts)
    {
        for (int i = pts.Count - 1; i > 0; i--)
        {
            Vec3 p = pts[i - 1], q = pts[i];
            if (Math.Abs(q.Z - p.Z) < 0.35) continue;
            pts.Insert(i, q.Z > p.Z ? new Vec3(p.X, p.Y, q.Z) : new Vec3(q.X, q.Y, p.Z));
        }
    }

    private bool HasStock(double x, double y, double r, double z)
    {
        double r2 = r * r;
        int i0 = Math.Max(0, (int)Math.Ceiling((x - r - _work.X0) / _work.Cell));
        int i1 = Math.Min(_work.Nx - 1, (int)Math.Floor((x + r - _work.X0) / _work.Cell));
        int j0 = Math.Max(0, (int)Math.Ceiling((y - r - _work.Y0) / _work.Cell));
        int j1 = Math.Min(_work.Ny - 1, (int)Math.Floor((y + r - _work.Y0) / _work.Cell));
        for (int j = j0; j <= j1; j++)
        {
            double dy = _work.Y0 + j * _work.Cell - y;
            int row = j * _work.Nx;
            for (int i = i0; i <= i1; i++)
            {
                double ddx = _work.X0 + i * _work.Cell - x;
                if (ddx * ddx + dy * dy <= r2 && _work.H[row + i] > z + 0.12) return true;
            }
        }

        return false;
    }

    /// <summary>Points on the curve Sd = offset, found by marching rays from the part centre.</summary>
    private List<(double X, double Y)> Outline(double offset, int n)
    {
        var list = new List<(double, double)>(n);
        for (int k = 0; k < n; k++)
        {
            double a = 2 * Math.PI * k / n, ux = Math.Cos(a), uy = Math.Sin(a);
            double lo = 0, hi = 160;
            for (int it = 0; it < 26; it++)
            {
                double mid = (lo + hi) / 2;
                if (_p.Sd(_p.CentreX + ux * mid, _p.CentreY + uy * mid) < offset) lo = mid;
                else hi = mid;
            }

            list.Add((_p.CentreX + ux * lo, _p.CentreY + uy * lo));
        }

        return list;
    }

    private void RapidAbove(double x, double y)
    {
        double zc = Math.Max(_pos.Z, ZClear);
        if (_pos.Z < zc) Emit(_pos.WithZ(zc), MoveKind.Rapid, RapidFeed);
        Emit(new Vec3(x, y, zc), MoveKind.Rapid, RapidFeed);
    }

    /// <summary>Retract, traverse and plunge to the start of the next cut.</summary>
    private void Link(Vec3 start, double rapidTo, double plungeFeed)
    {
        RapidAbove(start.X, start.Y);
        double zr = Math.Min(_pos.Z, Math.Max(start.Z, rapidTo));
        if (zr < _pos.Z) Emit(new Vec3(start.X, start.Y, zr), MoveKind.Rapid, RapidFeed);
        if (start.Z < _pos.Z) Emit(start, MoveKind.Plunge, Math.Max(60, plungeFeed));
    }

    private void FeedPath(List<Vec3> pts)
    {
        for (int i = 0; i < pts.Count; i++) Emit(pts[i], MoveKind.Cut, _feed);
    }

    /// <summary>Ramer-Douglas-Peucker in place.</summary>
    private static void Simplify(List<Vec3> pts, double tol)
    {
        int n = pts.Count;
        if (n < 3) return;
        var keep = new bool[n];
        keep[0] = keep[n - 1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, n - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            if (b - a < 2) continue;
            var pa = pts[a];
            var ab = pts[b] - pa;
            double len2 = ab.X * ab.X + ab.Y * ab.Y + ab.Z * ab.Z;
            double worst = -1;
            int at = -1;
            for (int i = a + 1; i < b; i++)
            {
                var ap = pts[i] - pa;
                double t = len2 < 1e-12 ? 0 : Math.Clamp((ap.X * ab.X + ap.Y * ab.Y + ap.Z * ab.Z) / len2, 0, 1);
                double ex = ap.X - ab.X * t, ey = ap.Y - ab.Y * t, ez = ap.Z - ab.Z * t;
                double d = ex * ex + ey * ey + ez * ez;
                if (d > worst)
                {
                    worst = d;
                    at = i;
                }
            }

            if (worst > tol * tol)
            {
                keep[at] = true;
                stack.Push((a, at));
                stack.Push((at, b));
            }
        }

        int w = 0;
        for (int i = 0; i < n; i++)
            if (keep[i])
                pts[w++] = pts[i];
        pts.RemoveRange(w, n - w);
    }

    private int Line(string text, int move = -1)
    {
        _lines.Add(text);
        _lineOp.Add(_op?.Index ?? -1);
        _lineMove.Add(move);
        return _lines.Count - 1;
    }

    private void Fixed(MoveKind kind, double seconds, string text)
    {
        int line = Line(text, _moves.Count);
        _moves.Add(new Move
        {
            A = _pos, B = _pos, Kind = kind, Op = (short)(_op?.Index ?? 0), Tool = (byte)_tool.Number,
            Line = line, T0 = _t, T1 = _t + seconds
        });
        _t += seconds;
    }

    private void Emit(Vec3 to, MoveKind kind, double feed)
    {
        double dist = Vec3.Dist(_pos, to);
        if (dist < 1e-6) return;
        double dur = Math.Max(0.02, dist / feed * 60);

        _sb.Clear();
        string g = kind == MoveKind.Rapid ? "G0" : kind == MoveKind.Probe ? "G31" : "G1";
        if (g != _modal)
        {
            _sb.Append(g).Append(' ');
            _modal = g;
        }

        if (Math.Abs(to.X - _pos.X) > 5e-4) _sb.Append('X').Append(Geo.Num(to.X)).Append(' ');
        if (Math.Abs(to.Y - _pos.Y) > 5e-4) _sb.Append('Y').Append(Geo.Num(to.Y)).Append(' ');
        if (Math.Abs(to.Z - _pos.Z) > 5e-4) _sb.Append('Z').Append(Geo.Num(to.Z)).Append(' ');
        if (kind != MoveKind.Rapid && Math.Abs(feed - _lastF) > 0.5)
        {
            _sb.Append('F').Append(((int)Math.Round(feed)).ToString(Geo.Inv));
            _lastF = feed;
        }

        int line = Line(_sb.ToString().TrimEnd(), _moves.Count);
        var mv = new Move
        {
            A = _pos, B = to, Kind = kind, Feed = (float)feed, Op = (short)(_op?.Index ?? 0), Tool = (byte)_tool.Number,
            Line = line, T0 = _t, T1 = _t + dur
        };
        if (mv.IsCutting && _tool.Cuts)
        {
            var kind2 = _op?.Kind ?? OpKind.Roughing;
            mv.Removed = (float)_work.StampMove(_tool, _pos, to, 0, 1, (byte)((int)kind2 + 1),
                Programme.Clamped(kind2) ? _limit : null, Programme.Flatten(kind2, _tool));
        }

        _moves.Add(mv);
        _t += dur;
        _pos = to;
    }
}
