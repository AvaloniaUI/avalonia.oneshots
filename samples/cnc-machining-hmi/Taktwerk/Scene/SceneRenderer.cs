using System;
using SkiaSharp;
using Taktwerk.Sim;

namespace Taktwerk.Scene;

/// <summary>
/// Draws the machining workspace with Skia. There is no depth buffer: solids are emitted back to
/// front as coloured triangles, shaded per vertex for a brushed metal look. Runs on the render thread.
/// </summary>
public sealed partial class SceneRenderer
{
    private readonly struct Mat
    {
        public readonly float R, G, B, Gloss, A;

        public Mat(float r, float g, float b, float gloss, float a = 1)
        {
            R = r;
            G = g;
            B = b;
            Gloss = gloss;
            A = a;
        }

        public Mat WithAlpha(float a) => new(R, G, B, Gloss, a);
    }

    private static readonly Mat Graphite = new(46, 50, 56, 0.35f);
    private static readonly Mat GraphiteDark = new(30, 33, 37, 0.25f);
    private static readonly Mat Satin = new(176, 182, 188, 0.75f);
    private static readonly Mat SatinDark = new(120, 126, 133, 0.6f);
    private static readonly Mat CastIron = new(74, 79, 86, 0.3f);
    private static readonly Mat Steel = new(150, 156, 164, 1.0f);
    private static readonly Mat SteelDark = new(72, 76, 82, 0.8f);
    private static readonly Mat ViseBlue = new(52, 66, 82, 0.45f);
    private static readonly Mat Orange = new(255, 106, 19, 0.5f);
    private static readonly Mat Carbide = new(96, 100, 108, 1.1f);
    private static readonly Mat Ruby = new(205, 30, 60, 1.2f);
    private static readonly Mat Ceramic = new(226, 226, 220, 0.6f);
    private static readonly Mat Granite = new(38, 40, 44, 0.5f);
    private static readonly Mat Tray = new(24, 26, 29, 0.15f);

    private const int Cap = 12000;
    private readonly SKPoint[] _tp = new SKPoint[Cap];
    private readonly SKColor[] _tc = new SKColor[Cap];
    private int _tn, _tLast;

    private readonly SKPaint _fill = new() { IsAntialias = true, Color = SKColors.White };
    private readonly SKPaint _line = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round };
    private readonly SKPaint _text = new() { IsAntialias = true };
    private readonly SKPaint _back = new();
    private readonly SKFont _font;
    private readonly SKFont _fontSmall;
    private readonly SKPathEffect _dash = SKPathEffect.CreateDash(new[] { 6f, 5f }, 0);
    private readonly SKPath _pathA = new(), _pathB = new(), _pathC = new(), _pathD = new(), _pathE = new(), _pathF = new();
    private readonly object _gate = new();
    private readonly float[] _sin = new float[65], _cos = new float[65];

    private Projector _pr = null!;
    private SceneState _s = null!;
    private float _lx, _ly, _lz, _hx, _hy, _hz, _vx, _vy, _vz;
    private double _lastClock;
    private float _spin;
    private SKShader? _backShader;
    private float _backW, _backH;

    private int _di0 = int.MaxValue, _dj0 = int.MaxValue, _di1 = -1, _dj1 = -1;

    public SceneRenderer(SKTypeface? typeface)
    {
        _font = new SKFont(typeface ?? SKTypeface.Default, 11) { Edging = SKFontEdging.Antialias };
        _fontSmall = new SKFont(typeface ?? SKTypeface.Default, 9.5f) { Edging = SKFontEdging.Antialias };
    }

    /// <summary>Called from the UI thread when cutting changed part of the height field.</summary>
    public void MarkDirty(int i0, int j0, int i1, int j1)
    {
        lock (_gate)
        {
            if (i0 < _di0) _di0 = i0;
            if (j0 < _dj0) _dj0 = j0;
            if (i1 > _di1) _di1 = i1;
            if (j1 > _dj1) _dj1 = j1;
        }
    }

    public void Render(SKCanvas canvas, SceneState s)
    {
        _pr = s.Projector;
        _s = s;
        float dt = (float)Math.Clamp(s.Clock - _lastClock, 0, 0.1);
        _lastClock = s.Clock;
        if (s.Rpm > 1) _spin += dt * (float)(5 + s.Rpm / 12000 * 26);

        _vx = _pr.Vx;
        _vy = _pr.Vy;
        _vz = _pr.Vz;
        Normalise(-0.42f, -0.50f, 0.76f, out _lx, out _ly, out _lz);
        Normalise(_lx + _vx, _ly + _vy, _lz + _vz, out _hx, out _hy, out _hz);

        DrawBackdrop(canvas);
        if (s.Mode == SceneMode.Machining) RenderMachining(canvas, dt);
        else RenderInspection(canvas);
        DrawTriad(canvas);
    }

    private static void Normalise(float x, float y, float z, out float ox, out float oy, out float oz)
    {
        float l = MathF.Sqrt(x * x + y * y + z * z);
        if (l < 1e-6f) l = 1;
        ox = x / l;
        oy = y / l;
        oz = z / l;
    }

    private void DrawBackdrop(SKCanvas canvas)
    {
        float w = _pr.Width, h = _pr.Height;
        if (_backShader == null || w != _backW || h != _backH)
        {
            _backShader?.Dispose();
            _backW = w;
            _backH = h;
            _backShader = SKShader.CreateRadialGradient(new SKPoint(w * 0.5f, h * 0.46f), MathF.Max(w, h) * 0.75f,
                new[] { new SKColor(0x2B, 0x30, 0x36), new SKColor(0x1A, 0x1D, 0x21), new SKColor(0x0F, 0x11, 0x13) },
                new[] { 0f, 0.55f, 1f }, SKShaderTileMode.Clamp);
        }

        _back.Shader = _backShader;
        canvas.DrawRect(0, 0, w, h, _back);
    }

    // ------------------------------------------------------------------ shading and primitives

    private SKColor Lit(in Mat m, float nx, float ny, float nz, float k = 1)
    {
        float d = nx * _lx + ny * _ly + nz * _lz;
        if (d < 0) d = 0;
        float hh = nx * _hx + ny * _hy + nz * _hz;
        if (hh < 0) hh = 0;
        float sp = hh * hh;
        sp *= sp;
        sp *= sp;
        sp *= sp;
        float nv = nx * _vx + ny * _vy + nz * _vz;
        float rz = 2 * nv * nz - _vz;
        float e = 1 - MathF.Abs(rz - 0.18f) * 2.3f;
        if (e < 0) e = 0;
        e *= e;
        float lum = (0.30f + 0.10f * nz + 0.62f * d) * k;
        float add = (sp * 0.8f + e * 0.2f) * m.Gloss * 150f * k;
        float r = m.R * lum + add, g = m.G * lum + add, b = m.B * lum + add * 1.04f;
        return new SKColor((byte)(r > 255 ? 255 : r), (byte)(g > 255 ? 255 : g), (byte)(b > 255 ? 255 : b),
            (byte)(m.A * 255));
    }

    private void Flush(SKCanvas canvas)
    {
        if (_tn == 0) return;
        for (int i = _tn; i < _tLast; i++) _tp[i] = default;
        _tLast = _tn;
        canvas.DrawVertices(SKVertexMode.Triangles, _tp, _tc, _fill);
        _tn = 0;
    }

    private SKCanvas _canvas = null!;

    private void Tri(SKPoint a, SKPoint b, SKPoint c, SKColor ca, SKColor cb, SKColor cc)
    {
        if (_tn + 3 > Cap) Flush(_canvas);
        int n = _tn;
        _tp[n] = a;
        _tp[n + 1] = b;
        _tp[n + 2] = c;
        _tc[n] = ca;
        _tc[n + 1] = cb;
        _tc[n + 2] = cc;
        _tn = n + 3;
    }

    private void Quad(SKPoint a, SKPoint b, SKPoint c, SKPoint d, SKColor ca, SKColor cb, SKColor cc, SKColor cd)
    {
        if (_tn + 6 > Cap) Flush(_canvas);
        int n = _tn;
        _tp[n] = a;
        _tp[n + 1] = b;
        _tp[n + 2] = c;
        _tp[n + 3] = a;
        _tp[n + 4] = c;
        _tp[n + 5] = d;
        _tc[n] = ca;
        _tc[n + 1] = cb;
        _tc[n + 2] = cc;
        _tc[n + 3] = ca;
        _tc[n + 4] = cc;
        _tc[n + 5] = cd;
        _tn = n + 6;
    }

    /// <summary>A flat rectangle from a corner and two edge vectors, cut into strips for a brushed look.</summary>
    private void Face(float px, float py, float pz, float ux, float uy, float uz, float wx, float wy, float wz,
        float nx, float ny, float nz, in Mat m, int strips = 1, int seed = 0, float grad = 0.07f)
    {
        if (!_pr.Facing(nx, ny, nz, px + (ux + wx) * 0.5f, py + (uy + wy) * 0.5f, pz + (uz + wz) * 0.5f)) return;
        for (int i = 0; i < strips; i++)
        {
            float t0 = (float)i / strips, t1 = (float)(i + 1) / strips;
            float k = strips > 1 ? 0.95f + 0.1f * (float)Geo.Hash(i * 7 + seed * 131) : 1;
            var c0 = Lit(m, nx, ny, nz, k * (1 + grad));
            var c1 = Lit(m, nx, ny, nz, k * (1 - grad));
            float ax = px + ux * t0, ay = py + uy * t0, az = pz + uz * t0;
            float bx = px + ux * t1, by = py + uy * t1, bz = pz + uz * t1;
            Quad(_pr.P(ax, ay, az), _pr.P(bx, by, bz), _pr.P(bx + wx, by + wy, bz + wz), _pr.P(ax + wx, ay + wy, az + wz),
                c0, c0, c1, c1);
        }
    }

    private void Box(float x0, float y0, float z0, float x1, float y1, float z1, in Mat m, int strips = 1, int seed = 0)
    {
        float dx = x1 - x0, dy = y1 - y0, dz = z1 - z0;
        Face(x0, y0, z1, dx, 0, 0, 0, dy, 0, 0, 0, 1, m, strips, seed, 0.03f);
        Face(x0, y0, z1, dx, 0, 0, 0, 0, -dz, 0, -1, 0, m, strips, seed + 1);
        Face(x0, y1, z1, dx, 0, 0, 0, 0, -dz, 0, 1, 0, m, strips, seed + 2);
        Face(x0, y0, z1, 0, dy, 0, 0, 0, -dz, -1, 0, 0, m, strips, seed + 3);
        Face(x1, y0, z1, 0, dy, 0, 0, 0, -dz, 1, 0, 0, m, strips, seed + 4);
    }

    private void Trig(int seg)
    {
        if (_sin[64] == seg) return;
        for (int i = 0; i <= seg; i++)
        {
            double a = 2 * Math.PI * i / seg;
            _sin[i] = (float)Math.Sin(a);
            _cos[i] = (float)Math.Cos(a);
        }

        _sin[64] = seg;
    }

    /// <summary>A vertical cylinder or cone section with smooth shading and optional rotating flute stripes.</summary>
    private void Cyl(float cx, float cy, float z0, float z1, float r0, float r1, in Mat m, int seg = 16,
        int flutes = 0, float twist = 0, bool cap = false, float phase = 0)
    {
        if (z1 <= z0) return;
        Trig(seg);
        float slope = (r0 - r1) / (z1 - z0);
        float inv = 1 / MathF.Sqrt(1 + slope * slope);
        float nzn = slope * inv;
        for (int i = 0; i < seg; i++)
        {
            float c0 = _cos[i], s0 = _sin[i], c1 = _cos[i + 1], s1 = _sin[i + 1];
            float mx = (c0 + c1) * 0.5f, my = (s0 + s1) * 0.5f;
            if (!_pr.Facing(mx * inv, my * inv, nzn, cx + mx * r0, cy + my * r0, (z0 + z1) * 0.5f)) continue;
            float k00 = 1, k01 = 1, k10 = 1, k11 = 1;
            if (flutes > 0)
            {
                float a0 = 6.2832f * i / seg, a1 = 6.2832f * (i + 1) / seg;
                k00 = Flute(flutes * (a0 - phase) + twist * z0);
                k01 = Flute(flutes * (a0 - phase) + twist * z1);
                k10 = Flute(flutes * (a1 - phase) + twist * z0);
                k11 = Flute(flutes * (a1 - phase) + twist * z1);
            }

            Quad(_pr.P(cx + c0 * r0, cy + s0 * r0, z0), _pr.P(cx + c1 * r0, cy + s1 * r0, z0),
                _pr.P(cx + c1 * r1, cy + s1 * r1, z1), _pr.P(cx + c0 * r1, cy + s0 * r1, z1),
                Lit(m, c0 * inv, s0 * inv, nzn, k00), Lit(m, c1 * inv, s1 * inv, nzn, k10),
                Lit(m, c1 * inv, s1 * inv, nzn, k11), Lit(m, c0 * inv, s0 * inv, nzn, k01));
        }

        if (cap && _vz > 0)
        {
            var cc = Lit(m, 0, 0, 1, 0.92f);
            var pc = _pr.P(cx, cy, z1);
            for (int i = 0; i < seg; i++)
                Tri(pc, _pr.P(cx + _cos[i] * r1, cy + _sin[i] * r1, z1), _pr.P(cx + _cos[i + 1] * r1, cy + _sin[i + 1] * r1, z1),
                    cc, cc, cc);
        }
    }

    private static float Flute(float a)
    {
        float s = MathF.Sin(a);
        return 0.72f + 0.34f * s;
    }

    private void Stroke(SKColor c, float width, bool dashed = false)
    {
        _line.Color = c;
        _line.StrokeWidth = width;
        _line.PathEffect = dashed ? _dash : null;
    }

    private void Line3(SKCanvas canvas, float ax, float ay, float az, float bx, float by, float bz)
    {
        var a = _pr.P(ax, ay, az);
        var b = _pr.P(bx, by, bz);
        canvas.DrawLine(a, b, _line);
    }

    private void Label(SKCanvas canvas, string text, SKPoint at, SKColor fg, SKColor bg, SKFont? font = null)
    {
        font ??= _font;
        float w = font.MeasureText(text, _text);
        var r = new SKRect(at.X - w / 2 - 5, at.Y - 8, at.X + w / 2 + 5, at.Y + 7);
        _text.Color = bg;
        canvas.DrawRoundRect(r, 2, 2, _text);
        _text.Color = fg;
        canvas.DrawText(text, at.X, at.Y + 3.6f, SKTextAlign.Center, font, _text);
    }

    private void DrawTriad(SKCanvas canvas)
    {
        float ox = _pr.Width - 46, oy = _pr.Height - 62, len = 24;
        Axis(canvas, ox, oy, _pr.Rx, _pr.Ux, len, "X", new SKColor(0xFF, 0x6A, 0x13));
        Axis(canvas, ox, oy, _pr.Ry, _pr.Uy, len, "Y", new SKColor(0xBF, 0xE6, 0xF5));
        Axis(canvas, ox, oy, _pr.Rz, _pr.Uz, len, "Z", new SKColor(0xFF, 0xFF, 0xFF));
    }

    private void Axis(SKCanvas canvas, float ox, float oy, float r, float u, float len, string name, SKColor c)
    {
        Stroke(c, 1.6f);
        float ex = ox + r * len, ey = oy - u * len;
        canvas.DrawLine(ox, oy, ex, ey, _line);
        _text.Color = c;
        canvas.DrawText(name, ox + r * (len + 9), oy - u * (len + 9) + 4, SKTextAlign.Center, _fontSmall, _text);
    }
}
