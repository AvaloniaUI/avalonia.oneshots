using System;
using System.Diagnostics;
using Avalonia.Media.Imaging;

namespace Aubera.Sim;

public enum Rep { B, Color, M, Pw }

public sealed class Pose
{
    public double X, Y, Rot, Tilt;
    public Pose Clone() => new() { X = X, Y = Y, Rot = Rot, Tilt = Tilt };
    public void Set(Pose p) { X = p.X; Y = p.Y; Rot = p.Rot; Tilt = p.Tilt; }
}

/// <summary>One retained imaging frame in beam space, with what is needed to re-simulate it.</summary>
public sealed class CineFrame
{
    public readonly byte[] Gray = new byte[Engine.N];
    public readonly byte[] Col = new byte[Engine.N];
    public bool HasCol;
    public double T;
    public Pose Pose = new();
    public int Version = -1, TraceCol;

    public CineFrame Copy()
    {
        var f = new CineFrame { HasCol = HasCol, T = T, Pose = Pose.Clone(), Version = Version, TraceCol = TraceCol };
        Buffer.BlockCopy(Gray, 0, f.Gray, 0, Engine.N);
        Buffer.BlockCopy(Col, 0, f.Col, 0, Engine.N);
        return f;
    }
}

public static class Palettes
{
    public static readonly uint[][] Gray = { MakeGray(1.0, 0.985, 0.94), MakeGray(0.95, 0.985, 1.0), MakeGray(1.0, 0.96, 0.88) };
    public static readonly uint[] Flow = MakeFlow();
    public static readonly uint[] Spectral = MakeGray(1.0, 0.95, 0.86, 0.8);

    static uint Pack(double r, double g, double b)
        => 0xFF000000 | ((uint)Math.Clamp((int)(r * 255), 0, 255) << 16) | ((uint)Math.Clamp((int)(g * 255), 0, 255) << 8) | (uint)Math.Clamp((int)(b * 255), 0, 255);

    static uint[] MakeGray(double tr, double tg, double tb, double gamma = 1.0)
    {
        var p = new uint[256];
        for (int i = 0; i < 256; i++)
        {
            double v = Math.Pow(i / 255.0, gamma);
            v = v * v * (3 - 2 * v) * 0.35 + v * 0.65;      // gentle S curve
            p[i] = Pack(v * tr, v * tg, v * tb);
        }
        return p;
    }

    static uint[] MakeFlow()
    {
        var p = new uint[256];
        for (int i = 0; i < 256; i++)
        {
            double c = (i - 128) / 127.0, t = Math.Abs(c);
            double a = 0.42 + 0.58 * Math.Min(1, t * 1.5), hi = Math.Max(0, (t - 0.5) / 0.5);
            p[i] = c >= 0 ? Pack(a, hi * 0.92, 0.04 + hi * 0.1) : Pack(0.03 + hi * 0.1, hi * 0.88, a);
        }
        return p;
    }
}

/// <summary>
/// The scanner: owns the scene, transducer field and imaging settings, synthesises each frame in
/// beam space, keeps the cine loop and the M-mode and spectral traces, and paints display bitmaps.
/// </summary>
public sealed unsafe class Engine
{
    public const int NL = Field.NL, NS = Field.NS, N = NL * NS;
    public const int TraceW = 360, PwH = 128, CineMax = 120, ThumbCount = 14, ThumbSize = 72;

    public ProbeSpec Probe = ProbeSpec.Linear;
    public Preset Preset = Preset.All[2];
    public Scene Scene = Scenes.Create("vascular");
    public Field F;
    public readonly Pose Pose = new();

    // Imaging settings
    public double Gain = 55, Freq = 7.5, DynRange = 60, Focus = 2, ColorScale = 40, ColorOpacity = 0.82;
    public readonly double[] Tgc = new double[8];
    public int Tint;
    public bool WantGray = true, WantColor, WantM, WantPw;
    public double MLineU, GateU, GateR = 0.5;
    public double BoxU0 = -0.66, BoxU1 = 0.66, BoxR0 = 0.1, BoxR1 = 0.84;

    // State
    public bool Frozen, Playing;
    public double PlaySpeed = 1, T;
    public int Version = 1, FrameNo;
    public double Fps = 30, SimMs;
    public int TraceCol;
    public double PwPsv, PwEdv;

    // Outputs
    public readonly byte[] Gray = new byte[N];
    public readonly byte[] Col = new byte[N];
    public readonly WriteableBitmap BmpGray = Field.NewBitmap(), BmpColor = Field.NewBitmap();
    public readonly WriteableBitmap BmpM = Field.NewBitmap(TraceW, NS), BmpPw = Field.NewBitmap(TraceW, PwH);
    public readonly WriteableBitmap[] Thumbs = new WriteableBitmap[ThumbCount];
    public readonly int[] ThumbFrame = new int[ThumbCount];
    public int ThumbN = ThumbCount;
    readonly long[] _thumbStamp = new long[ThumbCount];

    // Cine loop
    readonly CineFrame[] _ring = new CineFrame[CineMax];
    int _head;
    public int CineCount, CineIndex;

    // Work buffers
    readonly float[] _echo = new float[N], _spec = new float[N], _flow = new float[N];
    readonly ushort[] _sp = new ushort[N];
    readonly byte[] _pre = new byte[N];
    readonly float[] _rowGain = new float[NS], _pen = new float[NS], _nz = new float[NS], _rowRip = new float[NS], _lineRip = new float[NL];
    readonly int[] _blur = new int[NS];
    readonly float[] _bx = new float[NL], _bz = new float[NL], _bdx = new float[NL], _bdz = new float[NL];
    readonly float[] _env = new float[64];
    int _rowsVersion = -1, _phase, _stride = 2, _envN;
    double _playAcc, _fpsAcc; int _fpsFrames;
    readonly Stopwatch _sw = new();
    bool _hadFlow;

    public Engine()
    {
        F = new Field(Probe, 4);
        for (int i = 0; i < ThumbCount; i++) { Thumbs[i] = Field.NewBitmap(ThumbSize, ThumbSize); _thumbStamp[i] = -1; }
        Load(Preset, Probe);
    }

    public double Depth => F.Depth;
    public uint[] GrayPal => Palettes.Gray[Tint];
    public double SpectralScale => ColorScale * 2.4;

    public void Touch() => Version++;

    /// <summary>Loads an examination preset on a transducer: new anatomy, field and default settings.</summary>
    public void Load(Preset preset, ProbeSpec probe)
    {
        Preset = preset; Probe = probe;
        Scene = Scenes.Create(preset.Key);
        Pose.X = preset.X; Pose.Y = preset.Y; Pose.Rot = preset.Rot; Pose.Tilt = preset.Tilt;
        Gain = preset.Gain; DynRange = preset.DynRange; ColorScale = preset.ColorScale; Tint = preset.Tint;
        Freq = Math.Clamp(preset.Freq, probe.FreqMin, probe.FreqMax);
        double depth = Math.Clamp(preset.Depth, probe.DepthMin, probe.DepthMax);
        Focus = Math.Min(preset.Focus, depth);
        Array.Clear(Tgc);
        MLineU = preset.Key == "cardiac" ? -0.12 : 0; GateU = 0; GateR = 0.5;
        if (preset.Key == "vascular") GateR = 0.49;
        if (preset.Key == "cardiac") { GateU = 0.12; GateR = 0.5; }
        SetField(depth);
        Frozen = false; Playing = false;
        ClearCine();
    }

    public void SetDepth(double depth)
    {
        depth = Math.Clamp(depth, Probe.DepthMin, Probe.DepthMax);
        if (Math.Abs(depth - F.Depth) < 1e-6) return;
        SetField(depth);
        if (Focus > depth) Focus = depth;
    }

    void SetField(double depth)
    {
        F = new Field(Probe, depth);
        for (int i = 0; i < NL; i++)
        {
            F.BeamPlane(Field.LineU(i), out var ox, out var oz, out var dx, out var dz);
            _bx[i] = (float)ox; _bz[i] = (float)oz; _bdx[i] = (float)dx; _bdz[i] = (float)dz;
        }
        Version++;
        ClearTraces();
    }

    public void ClearCine()
    {
        CineCount = 0; CineIndex = 0; _head = 0;
        _fullNext = true;      // the first frame of a new recording traces every beam
        for (int i = 0; i < ThumbCount; i++) _thumbStamp[i] = -1;
    }

    bool _fullNext = true;

    public void ClearTraces()
    {
        TraceCol = 0;
        Fill(BmpM, 0xFF000000); Fill(BmpPw, 0xFF000000);
        _envN = 0; PwPsv = PwEdv = 0;
    }

    static void Fill(WriteableBitmap bmp, uint color)
    {
        using var fb = bmp.Lock();
        uint* p = (uint*)fb.Address;
        int n = fb.RowBytes / 4 * fb.Size.Height;
        for (int i = 0; i < n; i++) p[i] = color;
    }

    public CineFrame? Frame(int k)
    {
        if (CineCount == 0) return null;
        k = Math.Clamp(k, 0, CineCount - 1);
        return _ring[((_head - CineCount + k) % CineMax + CineMax) % CineMax];
    }

    // ─────────────────────────────────────────────── frame loop

    /// <summary>Advances the scanner by dt seconds. Returns true when the display changed.</summary>
    public bool Tick(double dt)
    {
        _fpsAcc += dt;
        if (!Frozen)
        {
            _sw.Restart();
            T += dt;
            Simulate(T, Pose, false);
            Composite();
            PushCine();
            UpdateTraces();
            Present();
            _sw.Stop();
            double ms = _sw.Elapsed.TotalMilliseconds;
            SimMs = SimMs * 0.9 + ms * 0.1;
            // Governor: trade temporal interleave of the geometry pass for frame rate
            if ((FrameNo & 15) == 0)
            {
                if (SimMs > 21 && _stride < 4) _stride++;
                else if (SimMs < 9 && _stride > 1) _stride--;
            }
            _fpsFrames++;
            if (_fpsAcc >= 1) { Fps = _fpsFrames / _fpsAcc; _fpsAcc = 0; _fpsFrames = 0; }
            return true;
        }

        if (_fpsAcc >= 1) { _fpsAcc = 0; _fpsFrames = 0; }
        bool changed = false;
        if (Playing && CineCount > 1)
        {
            _playAcc += dt * 30 * PlaySpeed;
            int adv = (int)_playAcc;
            if (adv > 0) { _playAcc -= adv; CineIndex = (CineIndex + adv) % CineCount; changed = true; }
        }
        var cur = Frame(CineIndex);
        if (cur != null && (changed || cur.Version != Version || _shown != cur || _shownVersion != Version))
        {
            ShowFrame(cur);
            changed = true;
        }
        // refresh stale neighbours a little at a time so filmstrip thumbnails follow setting changes
        if (!Playing && cur != null)
        {
            int budget = 1;
            for (int k = 0; k < CineCount && budget > 0; k++)
            {
                var fr = Frame(k)!;
                if (fr.Version != Version) { Resimulate(fr); budget--; _shown = null; }
            }
            if (_shown == null) ShowFrame(cur);
        }
        changed |= UpdateThumbs();
        return changed;
    }

    CineFrame? _shown; int _shownVersion;

    void ShowFrame(CineFrame fr)
    {
        if (fr.Version != Version) Resimulate(fr);
        Buffer.BlockCopy(fr.Gray, 0, Gray, 0, N);
        Buffer.BlockCopy(fr.Col, 0, Col, 0, N);
        Present();
        _shown = fr; _shownVersion = Version;
    }

    void Resimulate(CineFrame fr)
    {
        Simulate(fr.T, fr.Pose, true);
        Composite();
        Buffer.BlockCopy(Gray, 0, fr.Gray, 0, N);
        Buffer.BlockCopy(Col, 0, fr.Col, 0, N);
        fr.HasCol = WantColor; fr.Version = Version;
    }

    public void Freeze(bool on)
    {
        if (on == Frozen) return;
        Frozen = on; Playing = false; _playAcc = 0;
        if (on)
        {
            if (CineCount == 0) { Simulate(T, Pose, true); Composite(); PushCine(); }
            CineIndex = CineCount - 1; _shown = null;
            // frames recorded live are valid as they stand; only later setting changes re-simulate them
            for (int k = 0; k < CineCount; k++) Frame(k)!.Version = Version;
            for (int i = 0; i < ThumbCount; i++) _thumbStamp[i] = -1;
        }
        else { ClearCine(); _phase = 0; }
    }

    public void Step(int delta)
    {
        if (!Frozen || CineCount == 0) return;
        Playing = false;
        CineIndex = ((CineIndex + delta) % CineCount + CineCount) % CineCount;
    }

    public void Seek(int index)
    {
        if (!Frozen || CineCount == 0) return;
        CineIndex = Math.Clamp(index, 0, CineCount - 1);
    }

    bool UpdateThumbs()
    {
        bool any = false;
        if (CineCount == 0) return false;
        int step = Math.Max(1, (int)Math.Ceiling(Math.Max(F.W, F.H) / (double)ThumbSize));
        int tn = Math.Clamp(ThumbN, 2, ThumbCount);
        for (int t = 0; t < tn; t++)
        {
            int fi = (int)Math.Round(t * (CineCount - 1) / (double)(tn - 1));
            ThumbFrame[t] = fi;
            var fr = Frame(fi)!;
            if (fr.Version != Version) continue;
            long stamp = ((long)fi << 32) | (uint)Version;
            if (_thumbStamp[t] == stamp) continue;
            Fill(Thumbs[t], 0xFF000000);
            F.BlitThumb(fr.Gray, fr.HasCol ? fr.Col : null, GrayPal, Palettes.Flow, Thumbs[t], step);
            _thumbStamp[t] = stamp; any = true;
        }
        return any;
    }

    public int ThumbW => Math.Min(ThumbSize, F.W / Math.Max(1, (int)Math.Ceiling(Math.Max(F.W, F.H) / (double)ThumbSize)));
    public int ThumbH => Math.Min(ThumbSize, F.H / Math.Max(1, (int)Math.Ceiling(Math.Max(F.W, F.H) / (double)ThumbSize)));

    void PushCine()
    {
        var fr = _ring[_head] ??= new CineFrame();
        Buffer.BlockCopy(Gray, 0, fr.Gray, 0, N);
        if (WantColor) Buffer.BlockCopy(Col, 0, fr.Col, 0, N); else if (fr.HasCol) Array.Clear(fr.Col);
        fr.HasCol = WantColor; fr.T = T; fr.Pose.Set(Pose); fr.Version = Version; fr.TraceCol = TraceCol;
        _head = (_head + 1) % CineMax;
        if (CineCount < CineMax) CineCount++;
        CineIndex = CineCount - 1;
    }

    /// <summary>Deep copies of cine frames [from, to] for the examination record.</summary>
    public CineFrame[] CopyFrames(int from, int to)
    {
        from = Math.Clamp(from, 0, Math.Max(0, CineCount - 1)); to = Math.Clamp(to, from, Math.Max(0, CineCount - 1));
        var list = new CineFrame[to - from + 1];
        for (int k = from; k <= to; k++)
        {
            var fr = Frame(k)!;
            if (fr.Version != Version && Frozen) Resimulate(fr);
            list[k - from] = fr.Copy();
        }
        if (Frozen) _shown = null;
        return list;
    }

    // ─────────────────────────────────────────────── synthesis

    void BuildRows()
    {
        _rowsVersion = Version;
        double depth = F.Depth, dr = depth / NS;
        double gLin = Math.Pow(10, (Gain - 55) * 0.75 / 20);
        double pd = 58 / Freq;
        for (int j = 0; j < NS; j++)
        {
            double r = (j + 0.5) * dr;
            // smooth time-gain curve through the eight slider values
            double f = (j + 0.5) / NS * 8 - 0.5;
            int i1 = (int)Math.Floor(f); double t = f - i1;
            double p0 = TgcAt(i1 - 1), p1 = TgcAt(i1), p2 = TgcAt(i1 + 1), p3 = TgcAt(i1 + 2);
            double v = 0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (-p0 + 3 * p1 - 3 * p2 + p3) * t * t * t);
            double tgc = Math.Pow(10, v * 15 / 20);
            double fw = (r - Focus) / (0.16 * depth + 0.3);
            double boost = 1 + 0.24 * Math.Exp(-fw * fw);
            _rowGain[j] = (float)(gLin * tgc * boost);
            _pen[j] = (float)Math.Exp(-Math.Max(0, r - pd) * 0.5);
            _nz[j] = (float)(0.0012 * (0.55 + 1.7 * r / depth) * (1 + 5 * Math.Exp(-r / (0.012 * depth + 0.03))));
            double fq = (Probe.FreqMax - Freq) / (Probe.FreqMax - Probe.FreqMin) * 0.95;
            _blur[j] = Math.Clamp((int)(Math.Abs(r - Focus) / depth * 3.4 + fq), 0, 2);
            _rowRip[j] = (float)(0.07 * Math.Sin(r * Freq * 2.9) + 0.05 * Math.Sin(r * Freq * 1.13 + 1.2));
        }
    }

    double TgcAt(int i) => Tgc[Math.Clamp(i, 0, 7)];

    void Simulate(double t, Pose pose, bool full)
    {
        if (_rowsVersion != Version) BuildRows();
        Scene.BeginFrame(t);
        double rot = pose.Rot * Math.PI / 180, tilt = pose.Tilt * Math.PI / 180;
        float lx = (float)Math.Cos(rot), ly = (float)Math.Sin(rot);
        float nx = -ly, ny = lx;
        float st = (float)Math.Sin(tilt), ct = (float)Math.Cos(tilt);
        float cx = st * nx, cy = st * ny, cz = ct;
        // a trace of hand tremor keeps the speckle alive
        double jx = 0.012 * Math.Sin(t * 2.3) + 0.007 * Math.Sin(t * 5.9 + 1), jy = 0.010 * Math.Sin(t * 1.7 + 2) + 0.006 * Math.Sin(t * 4.3);
        float px = (float)(pose.X + lx * jx + nx * jy), py = (float)(pose.Y + ly * jx + ny * jy), pz = (float)(-F.Z0);
        float dr = F.Dr;
        float ks = (float)Math.Min(6.5 * Freq, 2.0 / (1.25 * dr));
        float cAtt = (float)(0.3 + 0.07 * Freq);
        Scene.SetContext(lx, ly, 0, cx, cy, cz, px, py, pz, ks, dr, cAtt);

        bool lin = Probe.Kind == ProbeKind.Linear;
        float ss = lin ? 0.342f : 0f, cs = lin ? 0.940f : 1f;
        bool wantFlow = WantColor || WantPw;
        if (wantFlow && !_hadFlow) full = true;
        if (_fullNext) { full = true; _fullNext = false; }
        if (!wantFlow && _hadFlow) Array.Clear(_flow);
        _hadFlow = wantFlow;
        int mIdx = (int)Math.Round((MLineU + 1) * 0.5 * (NL - 1)), gIdx = (int)Math.Round((GateU + 1) * 0.5 * (NL - 1));
        int stride = full ? 1 : _stride;
        if (!full) _phase = (_phase + 1) % stride;

        fixed (float* e = _echo, s = _spec, fl = _flow)
        fixed (ushort* sp = _sp)
        {
            for (int i = 0; i < NL; i++)
            {
                if (stride > 1 && i % stride != _phase
                    && !(WantM && Math.Abs(i - mIdx) <= 1) && !(WantPw && Math.Abs(i - gIdx) <= 1)) continue;
                float ox = _bx[i], oz = _bz[i], dx = _bdx[i], dz = _bdz[i];
                var b = new Beam
                {
                    Ox = px + lx * ox + cx * oz, Oy = py + ly * ox + cy * oz, Oz = pz + cz * oz,
                    Dx = lx * dx + cx * dz, Dy = ly * dx + cy * dz, Dz = cz * dz,
                    Pox = ox, Poz = oz, Pdx = dx, Pdz = dz, R0 = dr * 0.5f, Dr = dr,
                };
                b.Sx = b.Dx * cs + lx * ss; b.Sy = b.Dy * cs + ly * ss; b.Sz = b.Dz * cs;
                int o = i * NS;
                Scene.TraceBeam(b, NS, e + o, s + o, sp + o, fl + o, wantFlow);
            }
        }

        // speckle decorrelates with out-of-plane motion and drifts slowly in time
        _q = (pose.X * nx + pose.Y * ny) * 2.6 + pose.Rot * 0.045 + pose.Tilt * 0.11 + t * 0.28;
        _simT = t;
    }

    double _q, _simT;

    static uint Hash(uint x)
    {
        x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
        return x;
    }

    void Composite()
    {
        FrameNo++;
        double qn = Math.Floor(_q), qf = _q - qn;
        float wb = (float)(qf < 0.5 ? qf * 2 : 2 - qf * 2), wa = 1 - wb;
        float norm = 1f / MathF.Sqrt(wa * wa + wb * wb);
        int offB = (int)(Hash((uint)(long)qn * 2654435761u) & 0xFFFF);
        int offA = (int)(Hash((uint)(long)Math.Floor(_q + 0.5) * 40503u + 977u) & 0xFFFF);
        float dr = (float)DynRange, invDr = 1f / dr;
        int nseed = (int)(Hash((uint)(_simT * 1000)) & 0xFFFF);
        for (int i = 0; i < NL; i++) _lineRip[i] = (float)Math.Cos(i * 0.31 + _simT * 0.7);

        fixed (float* e = _echo, s = _spec, sa = Tex.SpeckleA, sb = Tex.SpeckleB, wn = Tex.White, rg = _rowGain, pn = _pen, nz = _nz, rr = _rowRip)
        fixed (ushort* sp = _sp)
        fixed (byte* pre = _pre, g = Gray)
        fixed (int* bl = _blur)
        {
            for (int i = 0; i < NL; i++)
            {
                float lr = _lineRip[i];
                int k = i * NS;
                for (int j = 0; j < NS; j++, k++)
                {
                    int si = sp[k];
                    float spv = (sa[(si + offA) & 0xFFFF] * wa + sb[(si + offB) & 0xFFFF] * wb - 1f) * norm + 1f;
                    if (spv < 0.03f) spv = 0.03f;
                    float a = (e[k] * spv + s[k] * (0.72f + 0.28f * spv)) * pn[j];
                    a += wn[(k * 13 + nseed) & 0xFFFF] * nz[j];
                    a *= rg[j] * (1f + rr[j] * lr);
                    float v = (MathF.Log(a + 1e-9f) * 8.6859f + dr) * invDr;
                    pre[k] = v <= 0f ? (byte)0 : v >= 1f ? (byte)255 : (byte)(v * 255f);
                }
            }
            // lateral resolution: beams widen away from the focal zone and at lower frequencies
            for (int i = 0; i < NL; i++)
            {
                int im = i > 0 ? -NS : 0, ip = i < NL - 1 ? NS : 0;
                int im2 = i > 1 ? -2 * NS : im, ip2 = i < NL - 2 ? 2 * NS : ip;
                int k = i * NS;
                for (int j = 0; j < NS; j++, k++)
                {
                    int w = bl[j];
                    if (w == 0) g[k] = pre[k];
                    else if (w == 1) g[k] = (byte)((pre[k + im] + 2 * pre[k] + pre[k + ip]) >> 2);
                    else g[k] = (byte)((pre[k + im2] + 2 * pre[k + im] + 2 * pre[k] + 2 * pre[k + ip] + pre[k + ip2]) >> 3);
                }
            }
        }

        if (WantColor) CompositeColor(nseed);
    }

    void CompositeColor(int nseed)
    {
        Array.Clear(Col);
        int i0 = (int)Math.Round((BoxU0 + 1) * 0.5 * (NL - 1)), i1 = (int)Math.Round((BoxU1 + 1) * 0.5 * (NL - 1));
        int j0 = (int)(BoxR0 * NS), j1 = Math.Min(NS - 1, (int)(BoxR1 * NS));
        float inv = (float)(1.0 / Math.Max(4, ColorScale));
        fixed (float* fl = _flow, wn = Tex.White)
        fixed (byte* c = Col, g = Gray)
        {
            for (int i = Math.Max(0, i0); i <= Math.Min(NL - 1, i1); i++)
            {
                int k = i * NS + j0;
                for (int j = j0; j <= j1; j++, k++)
                {
                    float v = fl[k];
                    if (v == 0f || g[k] > 170) continue;
                    float vn = v * inv + (wn[(k * 29 + nseed) & 0xFFFF] - 0.5f) * 0.12f;
                    if (vn > -0.085f && vn < 0.085f) continue;       // wall filter
                    if (vn > 1f) vn -= 2f; else if (vn < -1f) vn += 2f;   // aliasing above the scale
                    if (vn > 1f) vn = 1f; else if (vn < -1f) vn = -1f;
                    int ci = 128 + (int)(vn * 127f);
                    c[k] = (byte)(ci == 0 ? 1 : ci);
                }
            }
        }
    }

    void Present()
    {
        if (WantGray) F.Blit(Gray, null, GrayPal, Palettes.Flow, 0, BmpGray);
        if (WantColor) F.Blit(Gray, Col, GrayPal, Palettes.Flow, (int)(Math.Clamp(ColorOpacity, 0, 1) * 256), BmpColor);
    }

    void UpdateTraces()
    {
        int x0 = TraceCol;
        // M-mode: the beam under the M-line swept along time
        {
            int mIdx = Math.Clamp((int)Math.Round((MLineU + 1) * 0.5 * (NL - 1)), 0, NL - 1);
            var pal = GrayPal;
            using var fb = BmpM.Lock();
            uint* dst = (uint*)fb.Address; int stride = fb.RowBytes / 4;
            for (int j = 0; j < NS; j++)
            {
                uint c = pal[Gray[mIdx * NS + j]];
                dst[j * stride + x0] = c; dst[j * stride + x0 + 1] = c;
                dst[j * stride + (x0 + 2) % TraceW] = 0xFF000000; dst[j * stride + (x0 + 3) % TraceW] = 0xFF000000;
            }
        }
        // Spectral Doppler: velocity distribution inside the sample gate
        {
            int gi = Math.Clamp((int)Math.Round((GateU + 1) * 0.5 * (NL - 1)), 1, NL - 2);
            int gj = Math.Clamp((int)(GateR * NS), 4, NS - 5);
            float sum = 0; int n = 0;
            for (int i = gi - 1; i <= gi + 1; i++)
            for (int j = gj - 3; j <= gj + 3; j++)
            {
                float v = _flow[i * NS + j];
                if (v != 0f) { sum += v; n++; }
            }
            float vg = n > 2 ? sum / n : 0f;
            _env[_envN++ & 63] = vg;
            float mx = 0, mn = float.MaxValue;
            int cnt = Math.Min(_envN, 44);
            for (int q = 0; q < cnt; q++) { float a = Math.Abs(_env[(_envN - 1 - q) & 63]); if (a > mx) mx = a; if (a < mn) mn = a; }
            PwPsv = mx; PwEdv = cnt > 0 ? mn : 0;

            double scale = SpectralScale;
            var pal = Palettes.Spectral;
            using var fb = BmpPw.Lock();
            uint* dst = (uint*)fb.Address; int stride = fb.RowBytes / 4;
            uint seed = Hash((uint)FrameNo * 7919u);
            for (int col = 0; col < 2; col++)
            for (int b = 0; b < PwH; b++)
            {
                double vb = (1 - 2 * (b + 0.5) / PwH) * scale;
                float rnd = Tex.White[(int)((seed + (uint)(b * 131 + col * 17)) & 0xFFFF)];
                double inten = 0.035 * rnd;
                if (vg != 0 && Math.Abs(vb) > 0.035 * scale && Math.Sign(vb) == Math.Sign(vg))
                {
                    double rel = vb / vg;
                    if (rel <= 1) inten = (0.2 + 0.8 * Math.Pow(rel, 2.6)) * (0.45 + 0.75 * rnd);
                    else inten = Math.Exp(-(rel - 1) * 16) * (0.4 + 0.6 * rnd);
                }
                int pi = Math.Clamp((int)(inten * 255), 0, 255);
                dst[b * stride + x0 + col] = pal[pi];
                dst[b * stride + (x0 + 2 + col) % TraceW] = 0xFF000000;
            }
        }
        TraceCol = (TraceCol + 2) % TraceW;
    }

    /// <summary>Illustrative electrocardiogram sample for a cardiac phase 0..1 (R wave at 0).</summary>
    public static double Ecg(double ph)
    {
        static double G(double x, double c, double w) { double d = (x - c) / w; return Math.Exp(-d * d); }
        double p = ph;
        return 0.12 * G(p, 0.88, 0.028) - 0.12 * G(p, 0.985, 0.008) + 1.0 * G(p, 0.0, 0.012) + 1.0 * G(p, 1.0, 0.012)
             - 0.2 * G(p, 0.03, 0.01) + 0.26 * G(p, 0.3, 0.05);
    }
}
