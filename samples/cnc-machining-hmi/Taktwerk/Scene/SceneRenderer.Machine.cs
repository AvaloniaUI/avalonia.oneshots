using System;
using SkiaSharp;
using Taktwerk.Sim;

namespace Taktwerk.Scene;

public sealed partial class SceneRenderer
{
    private const float CarouselR = 105;
    private const float WallX = 372, WallY = 285, WallTop = 470;

    private struct Particle
    {
        public float X, Y, Z, Vx, Vy, Vz, Life, Max, Shade;
        public byte Kind;
    }

    private readonly Particle[] _parts = new Particle[260];
    private int _seed = 1;
    private float _carouselAngle;
    private bool _carouselInit;

    // tool path caches
    private Programme? _pathProg;
    private float[] _pw = Array.Empty<float>();
    private SKPoint[] _pp = Array.Empty<SKPoint>();
    private SKPoint[] _tmp = new SKPoint[256];
    private int[] _opRun0 = Array.Empty<int>(), _opRun1 = Array.Empty<int>();

    private float Rand()
    {
        _seed = unchecked(_seed * 1103515245 + 12345);
        return ((_seed >> 8) & 0xFFFF) / 65536f;
    }

    private void RenderMachining(SKCanvas canvas, float dt)
    {
        _canvas = canvas;
        var s = _s;
        var p = s.Project;
        float sx = (float)p.SizeX / 2, sy = (float)p.SizeY / 2, sz = (float)p.SizeZ;
        float zb = -sz, jawTop = -(sz - (float)p.Grip), tableZ = zb - 46, floorZ = tableZ - 110;
        float tx = (float)s.ToolPos.X, ty = (float)s.ToolPos.Y, tz = (float)s.ToolPos.Z;
        bool changing = s.ChangePhase >= 0;
        float lift = 0;
        if (changing)
        {
            float f = (float)s.ChangePhase;
            lift = f < 0.2f ? f / 0.2f : f > 0.8f ? (1 - f) / 0.2f : 1;
            lift = lift * lift * (3 - 2 * lift) * 115;
        }

        float nose = (float)s.NoseZ + lift;
        bool ghost = s.GhostMachine || _pr.Pose.Pitch > 1.02;
        float ga = ghost ? 0.13f : 1;

        // ---- enclosure and table
        if (s.ShowEnclosure)
        {
            Face(-WallX, -WallY, floorZ, 2 * WallX, 0, 0, 0, 2 * WallY, 0, 0, 0, 1, Tray, 12, 3, 0.02f);
            if (_vy < 0) Wall(-WallX, WallY, 2 * WallX, 0, 0, -1, floorZ, 11);
            else Wall(-WallX, -WallY, 2 * WallX, 0, 0, 1, floorZ, 12);
            if (_vx > 0) Wall(-WallX, -WallY, 0, 2 * WallY, 1, 0, floorZ, 13);
            else Wall(WallX, -WallY, 0, 2 * WallY, -1, 0, floorZ, 14);
        }

        Box(-285, -185, tableZ - 60, 285, 185, tableZ - 44, GraphiteDark, 1);
        Box(-270, -170, tableZ - 44, 270, 170, tableZ, CastIron, 14, 21);
        for (int k = -2; k <= 2; k++)
            Face(-270, k * 62 - 6, tableZ + 0.2f, 540, 0, 0, 0, 12, 0, 0, 0, 1, Tray, 1, 0, 0);

        // ---- vise
        Box(-96, -sy - 74, tableZ, 96, sy + 54, zb, ViseBlue, 5, 31);
        Flush(canvas);
        bool nearIsMinusY = _vy < 0;
        if (nearIsMinusY) Jaw(sy, sy + 36, zb, jawTop, 41);
        else Jaw(-sy - 36, -sy, zb, jawTop, 42);
        Flush(canvas);

        // ---- workpiece with the cutter slotted between its rows
        UpdateStock(s.Field.H, s.Field.Tag);
        bool jDesc = _vy < 0, iDesc = _vx < 0;
        var idx = Indices(iDesc, jDesc, false);
        int rows = _ny - 1;
        int jt = (int)MathF.Floor((ty - _y0) / _cell);
        int before = Math.Clamp(jDesc ? rows - jt : jt + 1, 0, rows);
        var tool = ToolLibrary.T(s.Tool);
        bool hasTool = !changing;
        bool low = hasTool && tz < 0.5f;
        bool outsideNear = (_vx < 0 ? tx < -sx : tx > sx) || (_vy < 0 ? ty < -sy : ty > sy);
        DrawStockRows(canvas, idx, 0, before, true);
        if (low && !outsideNear)
        {
            Tool(tool, tx, ty, tz, -1e6f, 0.5f, true, 1);
            Flush(canvas);
        }

        DrawStockRows(canvas, idx, before, rows, false);
        DrawSkirts(zb);
        if (nearIsMinusY) Jaw(-sy - 36, -sy, zb, jawTop, 42);
        else Jaw(sy, sy + 36, zb, jawTop, 41);
        if (low && outsideNear) Tool(tool, tx, ty, tz, -1e6f, 0.5f, true, 1);
        Flush(canvas);

        if (s.ShowStockGhost) StockGhost(canvas, sx, sy, zb);

        // ---- everything above the workpiece, far to near
        float cx = (float)CamBuilder.AtcX - CarouselR, cy = (float)CamBuilder.AtcY;
        float dCar = _pr.Depth(cx, cy, 250), dHead = _pr.Depth(tx, ty, nose + 60);
        bool bridgeFirst = _vy < 0;
        if (dCar >= dHead) Carousel(cx, cy, dt);
        if (bridgeFirst) Bridge(tx, ty, ga);
        Head(tool, tx, ty, tz, nose, hasTool, ga);
        if (!bridgeFirst) Bridge(tx, ty, ga);
        if (dCar < dHead) Carousel(cx, cy, dt);
        Flush(canvas);

        DrawPaths(canvas);
        Effects(canvas, dt, tool, tx, ty, tz, nose, zb);
    }

    private void Wall(float x, float y, float ux, float uy, float nx, float ny, float floorZ, int seed)
    {
        float band = 150;
        Face(x, y, floorZ + band, ux, uy, 0, 0, 0, -band, nx, ny, 0, SatinDark, 10, seed, 0.1f);
        Face(x, y, WallTop, ux, uy, 0, 0, 0, -(WallTop - floorZ - band), nx, ny, 0, Graphite, 6, seed + 50, 0.14f);
        var led = new Mat(150, 205, 225, 0);
        Face(x, y, WallTop - 26, ux, uy, 0, 0, 0, -5, nx, ny, 0, led, 1, 0, 0);
        Face(x, y, floorZ + band + 3, ux, uy, 0, 0, 0, -3, nx, ny, 0, Orange, 1, 0, 0);
    }

    private void Jaw(float y0, float y1, float zb, float top, int seed)
    {
        Box(-93, y0, zb, 93, y1, top, Steel, 8, seed);
        float m = (y0 + y1) / 2;
        Face(-70, m - 5, top + 0.2f, 140, 0, 0, 0, 10, 0, 0, 0, 1, SteelDark, 1, 0, 0);
    }

    private void StockGhost(SKCanvas canvas, float sx, float sy, float zb)
    {
        Stroke(new SKColor(0xBF, 0xE6, 0xF5, 0x58), 1);
        for (int k = 0; k < 4; k++)
        {
            float x = (k & 1) == 0 ? -sx : sx, y = (k & 2) == 0 ? -sy : sy;
            Line3(canvas, x, y, 0, x, y, zb);
        }

        Line3(canvas, -sx, -sy, 0, sx, -sy, 0);
        Line3(canvas, -sx, sy, 0, sx, sy, 0);
        Line3(canvas, -sx, -sy, 0, -sx, sy, 0);
        Line3(canvas, sx, -sy, 0, sx, sy, 0);

        var ice = new SKColor(0xBF, 0xE6, 0xF5);
        var bg = new SKColor(0x15, 0x17, 0x1A, 0xB0);
        float ey = _vy < 0 ? -sy : sy, ex = _vx < 0 ? -sx : sx;
        Label(canvas, "X " + (2 * sx).ToString("0", Geo.Inv), _pr.P(0, ey * 1.0f, 3), ice, bg, _fontSmall);
        Label(canvas, "Y " + (2 * sy).ToString("0", Geo.Inv), _pr.P(ex, 0, 3), ice, bg, _fontSmall);
    }

    // ------------------------------------------------------------------ tools and spindle

    private void Tool(ToolDef t, float x, float y, float tip, float clipLo, float clipHi, bool spinning, float alpha)
    {
        float r = (float)t.Radius, sr = (float)t.ShankDiameter / 2, fl = (float)t.FluteLength, st = (float)t.Stickout;
        float ph = spinning ? _spin : 0.4f * t.Number;
        var coat = new Mat((t.CoatingArgb >> 16) & 255, (t.CoatingArgb >> 8) & 255, t.CoatingArgb & 255, 1.1f, alpha);
        var shank = Steel.WithAlpha(alpha);
        float twist = 0.22f;
        switch (t.Kind)
        {
            case ToolKind.FaceMill:
                Sec(x, y, tip, 0, 4, r - 3, r, Carbide.WithAlpha(alpha), clipLo, clipHi, t.Flutes, 0, ph, false);
                Sec(x, y, tip, 4, fl, r, r, coat, clipLo, clipHi, t.Flutes, 0, ph, true);
                Sec(x, y, tip, fl, st, 12, 12, shank, clipLo, clipHi, 0, 0, 0, false);
                break;
            case ToolKind.BallNose:
                for (int k = 0; k < 4; k++)
                {
                    float a0 = k * 0.3927f, a1 = (k + 1) * 0.3927f;
                    Sec(x, y, tip, r * (1 - MathF.Cos(a0)), r * (1 - MathF.Cos(a1)), MathF.Max(0.2f, r * MathF.Sin(a0)),
                        r * MathF.Sin(a1), coat, clipLo, clipHi, t.Flutes, twist, ph, false);
                }

                Sec(x, y, tip, r, fl, r, r, coat, clipLo, clipHi, t.Flutes, twist, ph, sr < r);
                Sec(x, y, tip, fl, st, sr, sr, shank, clipLo, clipHi, 0, 0, 0, false);
                break;
            case ToolKind.Drill:
                Sec(x, y, tip, 0, r * 0.6f, 0.3f, r, coat, clipLo, clipHi, 2, 0.5f, ph, false);
                Sec(x, y, tip, r * 0.6f, fl, r, r, coat, clipLo, clipHi, 2, 0.5f, ph, sr < r);
                Sec(x, y, tip, fl, st, sr, sr, shank, clipLo, clipHi, 0, 0, 0, false);
                break;
            case ToolKind.SpotDrill:
            case ToolKind.Chamfer:
                Sec(x, y, tip, 0, r, 0.4f, r, coat, clipLo, clipHi, t.Flutes, 0, ph, false);
                Sec(x, y, tip, r, r + fl, r, r, coat, clipLo, clipHi, t.Flutes, 0, ph, sr < r);
                Sec(x, y, tip, r + fl, st, sr, sr, shank, clipLo, clipHi, 0, 0, 0, false);
                break;
            case ToolKind.Probe:
                Sec(x, y, tip, 0, 1.2f, 0.4f, 2.6f, Ruby.WithAlpha(alpha), clipLo, clipHi, 0, 0, 0, false);
                Sec(x, y, tip, 1.2f, 4.8f, 2.6f, 2.6f, Ruby.WithAlpha(alpha), clipLo, clipHi, 0, 0, 0, false);
                Sec(x, y, tip, 4.8f, 6, 2.6f, 1.4f, Ruby.WithAlpha(alpha), clipLo, clipHi, 0, 0, 0, false);
                Sec(x, y, tip, 6, 50, 1.4f, 1.4f, Ceramic.WithAlpha(alpha), clipLo, clipHi, 0, 0, 0, false);
                Sec(x, y, tip, 50, 60, 5, 20, Graphite.WithAlpha(alpha), clipLo, clipHi, 0, 0, 0, false);
                Sec(x, y, tip, 60, st - 8, 20, 20, Graphite.WithAlpha(alpha), clipLo, clipHi, 0, 0, 0, false);
                Sec(x, y, tip, st - 8, st - 4, 20.5f, 20.5f, Orange.WithAlpha(alpha), clipLo, clipHi, 0, 0, 0, false);
                Sec(x, y, tip, st - 4, st, 20, 20, Graphite.WithAlpha(alpha), clipLo, clipHi, 0, 0, 0, true);
                break;
            default:
                Sec(x, y, tip, 0, fl, r, r, coat, clipLo, clipHi, t.Flutes, t.Kind == ToolKind.Tap ? 1.2f : twist, ph, sr < r);
                Sec(x, y, tip, fl, st, sr, sr, shank, clipLo, clipHi, 0, 0, 0, false);
                break;
        }

        // holder
        float hb = MathF.Max(sr + 3.5f, 9);
        var holder = Steel.WithAlpha(alpha);
        Sec(x, y, tip, st, st + 26, hb, 15, holder, clipLo, clipHi, 0, 0, 0, false);
        Sec(x, y, tip, st + 26, st + 30, 22, 22, holder, clipLo, clipHi, 0, 0, 0, false);
        Sec(x, y, tip, st + 30, st + 34, 31.5f, 31.5f, holder, clipLo, clipHi, 0, 0, 0, true);
        Sec(x, y, tip, st + 34, st + 37, 26, 26, SteelDark.WithAlpha(alpha), clipLo, clipHi, 0, 0, 0, false);
        Sec(x, y, tip, st + 37, st + 41, 31.5f, 31.5f, holder, clipLo, clipHi, 0, 0, 0, true);
        Sec(x, y, tip, st + 41, st + 50, 24, 21, holder, clipLo, clipHi, 0, 0, 0, true);
    }

    private void Sec(float x, float y, float tip, float z0, float z1, float r0, float r1, in Mat m, float clipLo,
        float clipHi, int flutes, float twist, float phase, bool cap)
    {
        float a = tip + z0, b = tip + z1;
        if (b <= clipLo || a >= clipHi || b <= a) return;
        float ra = r0, rb = r1;
        if (a < clipLo)
        {
            ra = r0 + (r1 - r0) * (clipLo - a) / (b - a);
            a = clipLo;
        }

        bool cut = false;
        if (b > clipHi)
        {
            rb = r0 + (r1 - r0) * (clipHi - (tip + z0)) / (z1 - z0);
            b = clipHi;
            cut = true;
        }

        Cyl(x, y, a, b, ra, rb, m, r0 > 14 || r1 > 14 ? 22 : 14, flutes, twist, cap && !cut, phase);
    }

    private void Head(ToolDef tool, float tx, float ty, float tz, float nose, bool hasTool, float ga)
    {
        if (hasTool) Tool(tool, tx, ty, tz, 0.5f, 1e6f, true, 1);
        float a = MathF.Max(ga, 0.3f);
        Cyl(tx, ty, nose, nose + 14, 38, 38, SteelDark.WithAlpha(a), 24, 0, 0, false);
        Cyl(tx, ty, nose + 14, nose + 58, 47, 47, Steel.WithAlpha(a), 24, 0, 0, false);
        Cyl(tx, ty, nose + 58, nose + 64, 49, 49, Orange.WithAlpha(a), 24, 0, 0, false);
        Cyl(tx, ty, nose + 64, nose + 150, 62, 62, Satin.WithAlpha(ga), 28, 0, 0, true);
        Box(tx - 70, ty - 70, nose + 150, tx + 70, ty + 70, nose + 560, Graphite.WithAlpha(ga), 4, 61);
        Face(tx - 70, ty - 70.4f, nose + 260, 140, 0, 0, 0, 0, -8, 0, -1, 0, Orange.WithAlpha(ga), 1, 0, 0);
    }

    private void Bridge(float tx, float ty, float ga)
    {
        bool front = _vy < 0;
        if (front) BridgeBeam(ty, ga);
        Box(tx - 88, ty + 70, 318, tx + 88, ty + 104, 470, SatinDark.WithAlpha(ga), 3, 81);
        if (!front) BridgeBeam(ty, ga);
    }

    private void BridgeBeam(float ty, float ga)
    {
        Box(-WallX + 4, ty + 104, 335, WallX - 4, ty + 205, 450, Satin.WithAlpha(ga), 16, 91);
        Face(-WallX + 4, ty + 103.6f, 432, 2 * WallX - 8, 0, 0, 0, 0, -10, 0, -1, 0, SteelDark.WithAlpha(ga), 1, 0, 0);
        Face(-WallX + 4, ty + 103.6f, 365, 2 * WallX - 8, 0, 0, 0, 0, -10, 0, -1, 0, SteelDark.WithAlpha(ga), 1, 0, 0);
    }

    private void Carousel(float cx, float cy, float dt)
    {
        var s = _s;
        float step = 6.2832f / 12;
        float target;
        if (s.ChangePhase >= 0)
        {
            float f = Math.Clamp(((float)s.ChangePhase - 0.2f) / 0.6f, 0, 1);
            f = f * f * (3 - 2 * f);
            float a0 = -(s.ChangeFrom - 1) * step, a1 = -(s.ChangeTo - 1) * step;
            float d = a1 - a0;
            while (d > MathF.PI) d -= 6.2832f;
            while (d < -MathF.PI) d += 6.2832f;
            target = a0 + d * f;
        }
        else
        {
            target = -(s.Tool - 1) * step;
        }

        if (!_carouselInit || s.ChangePhase >= 0)
        {
            _carouselAngle = target;
            _carouselInit = true;
        }
        else
        {
            float d = target - _carouselAngle;
            while (d > MathF.PI) d -= 6.2832f;
            while (d < -MathF.PI) d += 6.2832f;
            _carouselAngle += d * MathF.Min(1, dt * 6);
        }

        Span<int> order = stackalloc int[12];
        Span<float> depth = stackalloc float[12];
        for (int k = 0; k < 12; k++)
        {
            float a = _carouselAngle + k * step;
            order[k] = k;
            depth[k] = _pr.Depth(cx + CarouselR * MathF.Cos(a), cy + CarouselR * MathF.Sin(a), 250);
        }

        for (int i = 1; i < 12; i++)
        {
            int o = order[i];
            float d = depth[i];
            int j = i - 1;
            while (j >= 0 && depth[j] < d)
            {
                depth[j + 1] = depth[j];
                order[j + 1] = order[j];
                j--;
            }

            depth[j + 1] = d;
            order[j + 1] = o;
        }

        float top = (float)CamBuilder.NoseZAtc;
        for (int q = 0; q < 12; q++)
        {
            int k = order[q];
            if (s.ChangePhase < 0 && k + 1 == s.Tool) continue;
            var t = ToolLibrary.T(k + 1);
            float a = _carouselAngle + k * step;
            float px = cx + CarouselR * MathF.Cos(a), py = cy + CarouselR * MathF.Sin(a);
            Tool(t, px, py, top - (float)ToolLibrary.Gauge(t), -1e6f, 1e6f, false, 1);
        }

        Cyl(cx, cy, top - 17, top - 11, 122, 122, Graphite, 32, 0, 0, true);
        Cyl(cx, cy, top - 11, top + 34, 40, 40, SatinDark, 20, 0, 0, true);
        Box(-WallX + 2, cy - 24, top - 4, cx - 30, cy + 24, top + 30, Graphite, 3, 77);
    }

    // ------------------------------------------------------------------ tool paths

    private void PreparePaths(Programme prog)
    {
        if (ReferenceEquals(prog, _pathProg)) return;
        _pathProg = prog;
        var moves = prog.Moves;
        int n = moves.Length + 1;
        if (_pw.Length < n * 3)
        {
            _pw = new float[n * 3];
            _pp = new SKPoint[n];
        }

        if (moves.Length > 0)
        {
            _pw[0] = (float)moves[0].A.X;
            _pw[1] = (float)moves[0].A.Y;
            _pw[2] = (float)moves[0].A.Z;
        }

        for (int i = 0; i < moves.Length; i++)
        {
            _pw[(i + 1) * 3] = (float)moves[i].B.X;
            _pw[(i + 1) * 3 + 1] = (float)moves[i].B.Y;
            _pw[(i + 1) * 3 + 2] = (float)moves[i].B.Z;
        }

        _opRun0 = new int[prog.Ops.Length];
        _opRun1 = new int[prog.Ops.Length];
        Array.Fill(_opRun0, -1);
        for (int r = 0; r < prog.Runs.Length; r++)
        {
            int op = prog.Runs[r].Op;
            if (op < 0 || op >= _opRun0.Length) continue;
            if (_opRun0[op] < 0) _opRun0[op] = r;
            _opRun1[op] = r + 1;
        }
    }

    private void DrawPaths(SKCanvas canvas)
    {
        var s = _s;
        var prog = s.Prog;
        if (prog.Moves.Length == 0) return;
        PreparePaths(prog);
        if (s.PathMode == 0 && s.HighlightOp < 0) return;

        int r0 = 0, r1 = prog.Runs.Length;
        if (s.PathMode == 1)
        {
            r0 = _opRun0[s.OpIndex];
            r1 = r0 < 0 ? 0 : _opRun1[s.OpIndex];
            if (r0 < 0) r0 = 0;
        }
        else if (s.PathMode == 0)
        {
            r1 = 0;
        }

        _pathA.Rewind();
        _pathB.Rewind();
        _pathC.Rewind();
        _pathD.Rewind();
        _pathE.Rewind();
        _pathF.Rewind();
        // Split the active move where the programme stands, which is not where the tool is during a manual tool call.
        int cur = Math.Clamp(s.MoveIndex, 0, prog.Moves.Length - 1);
        float fr = (float)Math.Clamp(s.MoveFrac, 0, 1);
        int ia = cur * 3, ib = ia + 3;
        var toolPt = _pr.P(_pw[ia] + (_pw[ib] - _pw[ia]) * fr, _pw[ia + 1] + (_pw[ib + 1] - _pw[ia + 1]) * fr,
            _pw[ia + 2] + (_pw[ib + 2] - _pw[ia + 2]) * fr);
        for (int r = r0; r < r1; r++) AddRun(prog.Runs[r], cur, toolPt);

        if (s.HighlightOp >= 0 && s.HighlightOp < _opRun0.Length && _opRun0[s.HighlightOp] >= 0)
        {
            using var hl = new SKPath();
            for (int r = _opRun0[s.HighlightOp]; r < _opRun1[s.HighlightOp]; r++)
            {
                var run = prog.Runs[r];
                if (run.Rapid) continue;
                ProjectRun(run.A, run.B + 1);
                hl.AddPoly(_pp.AsSpan(run.A, run.B - run.A + 2), false);
            }

            Stroke(new SKColor(0xFF, 0x6A, 0x13, 0x50), 4.5f);
            canvas.DrawPath(hl, _line);
            Stroke(new SKColor(0xFF, 0xD0, 0xA8, 0xE0), 1.2f);
            canvas.DrawPath(hl, _line);
        }

        // Old cuts and distant future fade back so the part stays readable; the work near the tool stands out.
        Stroke(new SKColor(0x2F, 0xD6, 0xF0, 0x34), 1f);
        canvas.DrawPath(_pathE, _line);
        Stroke(new SKColor(0xFF, 0xFF, 0xFF, 0x1C), 1f);
        canvas.DrawPath(_pathF, _line);
        Stroke(new SKColor(0xFF, 0xFF, 0xFF, 0x5A), 1f);
        canvas.DrawPath(_pathB, _line);
        Stroke(new SKColor(0xFF, 0xB0, 0x20, 0x60), 1f, true);
        canvas.DrawPath(_pathC, _line);
        Stroke(new SKColor(0xFF, 0xB0, 0x20, 0xB0), 1.1f, true);
        canvas.DrawPath(_pathD, _line);
        Stroke(new SKColor(0x2F, 0xD6, 0xF0, 0xDC), 1.3f);
        canvas.DrawPath(_pathA, _line);
        _line.PathEffect = null;
    }

    private const int RecentMoves = 520, AheadMoves = 640;

    private void ProjectRun(int a, int b)
    {
        var pr = _pr;
        for (int k = a; k <= b; k++) _pp[k] = pr.P(_pw[k * 3], _pw[k * 3 + 1], _pw[k * 3 + 2]);
    }

    /// <summary>Adds one run to the done or upcoming path, splitting it at the tool when it is the active one.</summary>
    private void AddRun(in PathRun run, int cur, SKPoint toolPt)
    {
        ProjectRun(run.A, run.B + 1);
        var done = run.Rapid ? _pathC : _pathA;
        var todo = run.Rapid ? _pathD : _pathB;
        if (run.B < cur)
        {
            bool old = run.B < cur - RecentMoves;
            if (!old) done.AddPoly(_pp.AsSpan(run.A, run.B - run.A + 2), false);
            else if (!run.Rapid) _pathE.AddPoly(_pp.AsSpan(run.A, run.B - run.A + 2), false);
        }
        else if (run.A > cur)
        {
            bool far = run.A > cur + AheadMoves;
            if (!far) todo.AddPoly(_pp.AsSpan(run.A, run.B - run.A + 2), false);
            else if (!run.Rapid) _pathF.AddPoly(_pp.AsSpan(run.A, run.B - run.A + 2), false);
        }
        else
        {
            int nd = cur - run.A + 2;
            if (_tmp.Length < Math.Max(nd, run.B - cur + 2)) _tmp = new SKPoint[Math.Max(nd, run.B - cur + 2) * 2];
            _pp.AsSpan(run.A, nd - 1).CopyTo(_tmp);
            _tmp[nd - 1] = toolPt;
            done.AddPoly(_tmp.AsSpan(0, nd), false);
            int nt = run.B - cur + 2;
            _tmp[0] = toolPt;
            _pp.AsSpan(cur + 1, nt - 1).CopyTo(_tmp.AsSpan(1));
            todo.AddPoly(_tmp.AsSpan(0, nt), false);
        }
    }

    // ------------------------------------------------------------------ coolant, chips, markers

    private void Effects(SKCanvas canvas, float dt, ToolDef tool, float tx, float ty, float tz, float nose, float zb)
    {
        var s = _s;
        bool wet = s.ShowCoolant && s.Coolant && !s.Halted && s.ChangePhase < 0 && s.Rpm > 50;
        if (wet)
        {
            float t = (float)(s.Clock * 60 % 22);
            for (int k = -1; k <= 1; k += 2)
            {
                var a = _pr.P(tx + k * 40, ty - 26, nose + 4);
                var b = _pr.P(tx + k * 5, ty - 3, tz + 5);
                var c = _pr.P(tx + k * 30, ty - 18, (nose + tz) / 2 + 14);
                _pathA.Rewind();
                _pathA.MoveTo(a);
                _pathA.QuadTo(c, b);
                Stroke(new SKColor(0xBF, 0xE6, 0xF5, 0x46), 3.4f);
                canvas.DrawPath(_pathA, _line);
                _line.Color = new SKColor(0xE8, 0xF8, 0xFF, 0xB0);
                _line.StrokeWidth = 1.2f;
                using var fx = SKPathEffect.CreateDash(new[] { 7f, 15f }, -t);
                _line.PathEffect = fx;
                canvas.DrawPath(_pathA, _line);
                _line.PathEffect = null;
            }
        }

        // spawn
        if (s.Cutting && s.ChangePhase < 0 && dt > 0)
        {
            float r = (float)tool.Radius;
            int chips = s.ShowChips ? 5 : 0, drops = wet ? 3 : 0;
            for (int n = 0; n < chips + drops; n++)
            {
                int slot = -1;
                for (int k = 0; k < _parts.Length; k++)
                    if (_parts[k].Life <= 0)
                    {
                        slot = k;
                        break;
                    }

                if (slot < 0) break;
                bool chip = n < chips;
                float a = Rand() * 6.2832f, sp = chip ? 90 + Rand() * 170 : 40 + Rand() * 90;
                ref var q = ref _parts[slot];
                q.X = tx + MathF.Cos(a) * r * 0.8f;
                q.Y = ty + MathF.Sin(a) * r * 0.8f;
                q.Z = tz + 1 + Rand() * 3;
                q.Vx = MathF.Cos(a) * sp;
                q.Vy = MathF.Sin(a) * sp;
                q.Vz = chip ? 90 + Rand() * 210 : 40 + Rand() * 120;
                q.Max = q.Life = chip ? 0.45f + Rand() * 0.5f : 0.3f + Rand() * 0.3f;
                q.Shade = 0.6f + Rand() * 0.6f;
                q.Kind = (byte)(chip ? 0 : 1);
            }
        }

        var look = s.Look;
        for (int k = 0; k < _parts.Length; k++)
        {
            ref var q = ref _parts[k];
            if (q.Life <= 0) continue;
            q.Life -= dt;
            q.Vz -= 700 * dt;
            q.X += q.Vx * dt;
            q.Y += q.Vy * dt;
            q.Z += q.Vz * dt;
            if (q.Z < zb - 40) q.Life = 0;
            if (q.Life <= 0) continue;
            var pt = _pr.P(q.X, q.Y, q.Z);
            float fade = MathF.Min(1, q.Life / q.Max * 2.2f);
            SKColor c;
            float sz;
            if (q.Kind == 0)
            {
                float sh = q.Shade;
                c = new SKColor((byte)MathF.Min(255, look.CutR * sh), (byte)MathF.Min(255, look.CutG * sh),
                    (byte)MathF.Min(255, look.CutB * sh), (byte)(fade * 255));
                sz = 1.9f;
            }
            else
            {
                c = new SKColor(0xD6, 0xF0, 0xFA, (byte)(fade * 150));
                sz = 1.4f;
            }

            float ax = MathF.Cos(k * 1.7f) * sz, ay = MathF.Sin(k * 1.7f) * sz;
            Tri(new SKPoint(pt.X + ax, pt.Y + ay), new SKPoint(pt.X - ay, pt.Y + ax), new SKPoint(pt.X - ax * 0.6f, pt.Y - ay * 1.3f), c, c, c);
        }

        Flush(canvas);

        // tool tip marker
        if (s.ChangePhase < 0)
        {
            var tip = _pr.P(tx, ty, tz);
            Stroke(new SKColor(0xFF, 0x6A, 0x13, 0xD0), 1.2f);
            canvas.DrawCircle(tip, 5, _line);
        }
    }
}
