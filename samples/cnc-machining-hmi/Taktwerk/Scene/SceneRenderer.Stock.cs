using System;
using SkiaSharp;
using Taktwerk.Sim;

namespace Taktwerk.Scene;

public sealed partial class SceneRenderer
{
    private static readonly (byte R, byte G, byte B)[] OpColours =
    {
        (86, 150, 214), (255, 122, 40), (255, 176, 32), (170, 120, 255), (236, 92, 190),
        (61, 220, 132), (47, 214, 240), (255, 140, 190), (190, 230, 70), (200, 200, 200)
    };

    /// <summary>Surface roughness class per operation kind, 0 finest to 4 coarsest.</summary>
    private static readonly int[] FinishClass = { 2, 4, 3, 3, 3, 2, 1, 0, 2, 2 };

    private static readonly (byte R, byte G, byte B)[] FinishColours =
    {
        (60, 120, 255), (47, 214, 240), (61, 220, 132), (255, 190, 40), (255, 106, 19)
    };

    private int _nx, _ny;
    private float _cell, _x0, _y0;
    private float[] _h = Array.Empty<float>();
    private byte[] _tag = Array.Empty<byte>();
    private SKPoint[] _sp = Array.Empty<SKPoint>();
    private SKColor[] _sc = Array.Empty<SKColor>();
    private readonly ushort[]?[] _idx = new ushort[4][];
    private readonly ushort[]?[] _idxPart = new ushort[4][];
    private ushort[] _idxA = Array.Empty<ushort>(), _idxB = Array.Empty<ushort>();
    private int _idxALast, _idxBLast;
    private Projector? _stockProj;
    private long _style = -1;

    private void UpdateStock(float[] h, byte[] tag)
    {
        var s = _s;
        var f = s.Field;
        int i0, j0, i1, j1;
        lock (_gate)
        {
            i0 = _di0;
            j0 = _dj0;
            i1 = _di1;
            j1 = _dj1;
            _di0 = _dj0 = int.MaxValue;
            _di1 = _dj1 = -1;
        }

        long style = ((long)s.Revision << 20) ^ ((long)s.Look.GetHashCode() << 4) ^ (s.RemovalMap ? 1 : 0) ^
                     ((int)s.Mode << 1) ^ (s.InspectColour << 2);
        bool all = false;
        if (!ReferenceEquals(h, _h) || _nx != f.Nx || _ny != f.Ny)
        {
            _h = h;
            _tag = tag;
            _nx = f.Nx;
            _ny = f.Ny;
            _cell = (float)f.Cell;
            _x0 = (float)f.X0;
            _y0 = (float)f.Y0;
            if (_sp.Length != _nx * _ny)
            {
                _sp = new SKPoint[_nx * _ny];
                _sc = new SKColor[_nx * _ny];
                int n = (_nx - 1) * (_ny - 1) * 6;
                _idxA = new ushort[n];
                _idxB = new ushort[n];
                _idxALast = _idxBLast = n;
            }

            for (int q = 0; q < 4; q++) _idx[q] = _idxPart[q] = null;
            all = true;
        }

        _tag = tag;
        if (style != _style)
        {
            _style = style;
            all = true;
        }

        if (all)
        {
            i0 = j0 = 0;
            i1 = _nx - 1;
            j1 = _ny - 1;
        }

        bool reproject = !_pr.SameView(_stockProj);
        _stockProj = _pr;
        if (i1 >= i0 && j1 >= j0)
        {
            i0 = Math.Max(0, i0 - 1);
            j0 = Math.Max(0, j0 - 1);
            i1 = Math.Min(_nx - 1, i1 + 1);
            j1 = Math.Min(_ny - 1, j1 + 1);
            ShadeStock(i0, j0, i1, j1);
            if (!reproject) ProjectStock(i0, j0, i1, j1);
        }

        if (reproject) ProjectStock(0, 0, _nx - 1, _ny - 1);
    }

    private void ProjectStock(int i0, int j0, int i1, int j1)
    {
        var pr = _pr;
        for (int j = j0; j <= j1; j++)
        {
            float y = _y0 + j * _cell;
            int row = j * _nx;
            for (int i = i0; i <= i1; i++)
                _sp[row + i] = pr.P(_x0 + i * _cell, y, _h[row + i]);
        }
    }

    private void ShadeStock(int i0, int j0, int i1, int j1)
    {
        var s = _s;
        var look = s.Look;
        float gloss = look.Gloss;
        float floor = (float)s.Project.Floor;
        float range = MathF.Max(1, -floor);
        bool inspect = s.Mode == SceneMode.Inspection;
        Normalise(_lx - 0.1f, _ly - 0.5f, _lz + 0.85f, out float sx, out float sy, out float sz);
        float inv2 = 1 / (2 * _cell);
        for (int j = j0; j <= j1; j++)
        {
            int row = j * _nx;
            for (int i = i0; i <= i1; i++)
            {
                int k = row + i;
                float hh = _h[k];
                float gx = (_h[i > 0 ? k - 1 : k] - _h[i < _nx - 1 ? k + 1 : k]) * inv2;
                float gy = (_h[j > 0 ? k - _nx : k] - _h[j < _ny - 1 ? k + _nx : k]) * inv2;
                float inv = 1 / MathF.Sqrt(gx * gx + gy * gy + 1);
                float nx = gx * inv, ny = gy * inv, nz = inv;
                float d = nx * _lx + ny * _ly + nz * _lz;
                if (d < 0) d = 0;
                float sp = nx * sx + ny * sy + nz * sz;
                if (sp < 0) sp = 0;
                sp *= sp;
                sp *= sp;
                sp *= sp;
                sp *= sp;

                byte t = _tag[k];
                float r, g, b, lum = 0.32f + 0.70f * d;
                if (t == 0)
                {
                    r = look.RawR;
                    g = look.RawG;
                    b = look.RawB;
                    lum *= 0.95f + 0.1f * (float)Geo.Hash(j * 131 + (i >> 2));
                    sp *= 0.3f;
                }
                else
                {
                    r = look.CutR;
                    g = look.CutG;
                    b = look.CutB;
                    float depth = Math.Clamp((hh - floor) / range, 0, 1);
                    lum *= 0.70f + 0.30f * depth;
                    lum *= 0.985f + 0.03f * (float)Geo.Hash(k);
                    if (inspect && s.InspectColour == 1)
                    {
                        float dev = (float)s.Project.Deviation(_x0 + i * _cell, _y0 + j * _cell) / 25f;
                        Ramp(dev, out float cr, out float cg, out float cb);
                        r = r * 0.15f + cr * 0.85f;
                        g = g * 0.15f + cg * 0.85f;
                        b = b * 0.15f + cb * 0.85f;
                        sp *= 0.3f;
                    }
                    else if (inspect && s.InspectColour == 2)
                    {
                        var c = FinishColours[FinishClass[Math.Min(t - 1, 9)]];
                        r = r * 0.2f + c.R * 0.8f;
                        g = g * 0.2f + c.G * 0.8f;
                        b = b * 0.2f + c.B * 0.8f;
                        sp *= 0.3f;
                    }
                    else if (!inspect && s.RemovalMap)
                    {
                        var c = OpColours[Math.Min(t - 1, 9)];
                        r = r * 0.4f + c.R * 0.6f;
                        g = g * 0.4f + c.G * 0.6f;
                        b = b * 0.4f + c.B * 0.6f;
                        sp *= 0.4f;
                    }
                }

                float add = sp * gloss * 95f;
                r = r * lum + add;
                g = g * lum + add;
                b = b * lum + add;
                _sc[k] = new SKColor((byte)(r > 255 ? 255 : r), (byte)(g > 255 ? 255 : g), (byte)(b > 255 ? 255 : b));
            }
        }
    }

    /// <summary>Blue to green to red, for values from -1 to 1.</summary>
    private static void Ramp(float v, out float r, out float g, out float b)
    {
        v = Math.Clamp(v, -1, 1) * 2 + 2;
        int k = Math.Min(3, (int)v);
        float t = v - k;
        var a = FinishColours[k];
        var c = FinishColours[k + 1];
        if (k == 3) c = (255, 59, 48);
        r = a.R + (c.R - a.R) * t;
        g = a.G + (c.G - a.G) * t;
        b = a.B + (c.B - a.B) * t;
    }

    private ushort[] Indices(bool iDesc, bool jDesc, bool partOnly)
    {
        int q = (iDesc ? 1 : 0) | (jDesc ? 2 : 0);
        var cache = partOnly ? _idxPart : _idx;
        if (cache[q] != null) return cache[q]!;
        int rows = _ny - 1, cols = _nx - 1;
        var idx = new ushort[rows * cols * 6];
        float cut = (float)_s.Project.Floor + 0.05f;
        int w = 0;
        for (int rj = 0; rj < rows; rj++)
        {
            int j = jDesc ? rows - 1 - rj : rj;
            for (int ci = 0; ci < cols; ci++)
            {
                int i = iDesc ? cols - 1 - ci : ci;
                int a = j * _nx + i, b = a + 1, c = a + _nx + 1, d = a + _nx;
                if (partOnly && _h[a] <= cut && _h[b] <= cut && _h[c] <= cut && _h[d] <= cut)
                {
                    w += 6;
                    continue;
                }

                idx[w++] = (ushort)a;
                idx[w++] = (ushort)b;
                idx[w++] = (ushort)c;
                idx[w++] = (ushort)a;
                idx[w++] = (ushort)c;
                idx[w++] = (ushort)d;
            }
        }

        cache[q] = idx;
        return idx;
    }

    /// <summary>Draws the rows of the height field that lie beyond the tool, or the rest of them.</summary>
    private void DrawStockRows(SKCanvas canvas, ushort[] full, int rowFrom, int rowTo, bool first)
    {
        int rowLen = (_nx - 1) * 6;
        int a = rowFrom * rowLen, n = (rowTo - rowFrom) * rowLen;
        if (n <= 0) return;
        var dst = first ? _idxA : _idxB;
        int last = first ? _idxALast : _idxBLast;
        Array.Copy(full, a, dst, 0, n);
        if (last > n) Array.Clear(dst, n, last - n);
        if (first) _idxALast = n;
        else _idxBLast = n;
        canvas.DrawVertices(SKVertexMode.Triangles, _sp, null, _sc, dst, _fill);
    }

    private void DrawSkirts(float zb)
    {
        var look = _s.Look;
        var raw = new Mat(look.RawR, look.RawG, look.RawB, 0.3f);
        int j = _vy < 0 ? 0 : _ny - 1;
        float ny = _vy < 0 ? -1 : 1;
        float y = _y0 + j * _cell;
        for (int i = 0; i < _nx - 1; i++)
        {
            float xa = _x0 + i * _cell, xb = xa + _cell;
            var c = Lit(raw, 0, ny, 0, 0.94f + 0.12f * (float)Geo.Hash(i * 3 + 9));
            var cd = Lit(raw, 0, ny, 0, 0.8f);
            Quad(_sp[j * _nx + i], _sp[j * _nx + i + 1], _pr.P(xb, y, zb), _pr.P(xa, y, zb), c, c, cd, cd);
        }

        int ii = _vx < 0 ? 0 : _nx - 1;
        float nx = _vx < 0 ? -1 : 1;
        float x = _x0 + ii * _cell;
        for (int jj = 0; jj < _ny - 1; jj++)
        {
            float ya = _y0 + jj * _cell, yb = ya + _cell;
            var c = Lit(raw, nx, 0, 0, 0.94f + 0.12f * (float)Geo.Hash(jj * 3 + 4));
            var cd = Lit(raw, nx, 0, 0, 0.8f);
            Quad(_sp[jj * _nx + ii], _sp[(jj + 1) * _nx + ii], _pr.P(x, yb, zb), _pr.P(x, ya, zb), c, c, cd, cd);
        }
    }

    // ------------------------------------------------------------------ inspection

    private void RenderInspection(SKCanvas canvas)
    {
        _canvas = canvas;
        var s = _s;
        var p = s.Project;
        float sx = (float)p.SizeX / 2, sy = (float)p.SizeY / 2, floor = (float)p.Floor;

        Box(-sx - 46, -sy - 40, floor - 26, sx + 46, sy + 40, floor, Granite, 9, 71);
        Flush(canvas);
        Stroke(new SKColor(0xBF, 0xE6, 0xF5, 0x30), 1);
        for (int k = -4; k <= 4; k++)
        {
            float gx = k * (sx + 46) / 4.5f;
            Line3(canvas, gx, -sy - 40, floor + 0.05f, gx, sy + 40, floor + 0.05f);
        }

        for (int k = -3; k <= 3; k++)
        {
            float gy = k * (sy + 40) / 3.5f;
            Line3(canvas, -sx - 46, gy, floor + 0.05f, sx + 46, gy, floor + 0.05f);
        }

        UpdateStock(s.Prog.FinalH, s.Prog.FinalTag);
        var idx = Indices(_vx < 0, _vy < 0, true);
        canvas.DrawVertices(SKVertexMode.Triangles, _sp, null, _sc, idx, _fill);

        var feats = p.Features;
        for (int pass = 0; pass < 2; pass++)
        for (int i = 0; i < feats.Length; i++)
        {
            bool sel = i == s.SelectedFeature;
            if (sel != (pass == 1)) continue;
            DrawFeature(canvas, feats[i], sel);
        }
    }

    public static Vec3 FeatureAnchor(FeatureDef f)
    {
        switch (f.Kind)
        {
            case FeatureKind.Diameter:
            {
                double r = Math.Abs(f.B.X - f.A.X);
                return new Vec3(f.A.X + r * 0.7071, f.A.Y - r * 0.7071, f.A.Z + 3);
            }
            case FeatureKind.Depth:
                return new Vec3(f.A.X, f.A.Y, f.A.Z + 9);
            default:
                return new Vec3((f.A.X + f.B.X) / 2 + f.Offset.X, (f.A.Y + f.B.Y) / 2 + f.Offset.Y,
                    (f.A.Z + f.B.Z) / 2 + f.Offset.Z + 2);
        }
    }

    public static string FeatureText(FeatureDef f) =>
        (f.Kind == FeatureKind.Diameter ? "Ø" : "") + f.Measured.ToString("0.000", Geo.Inv);

    private void DrawFeature(SKCanvas canvas, FeatureDef f, bool selected)
    {
        var col = !f.InTolerance ? new SKColor(0xFF, 0x3B, 0x30) : selected ? new SKColor(0xFF, 0x6A, 0x13) : new SKColor(0xBF, 0xE6, 0xF5);
        byte alpha = selected ? (byte)255 : (byte)170;
        Stroke(col.WithAlpha(alpha), selected ? 2.2f : 1.2f);
        float ax = (float)f.A.X, ay = (float)f.A.Y, az = (float)f.A.Z + 0.6f;
        float bx = (float)f.B.X, by = (float)f.B.Y, bz = (float)f.B.Z + 0.6f;
        switch (f.Kind)
        {
            case FeatureKind.Diameter:
            {
                float r = MathF.Abs(bx - ax);
                _pathA.Rewind();
                for (int k = 0; k <= 48; k++)
                {
                    double a = 2 * Math.PI * k / 48;
                    var pt = _pr.P(ax + r * (float)Math.Cos(a), ay + r * (float)Math.Sin(a), az);
                    if (k == 0) _pathA.MoveTo(pt);
                    else _pathA.LineTo(pt);
                }

                canvas.DrawPath(_pathA, _line);
                Line3(canvas, ax - r * 0.7071f, ay + r * 0.7071f, az, ax + r * 0.7071f, ay - r * 0.7071f, az);
                break;
            }
            case FeatureKind.Depth:
            {
                Line3(canvas, ax, ay, az + 8, ax, ay, bz);
                Line3(canvas, ax - 3, ay, az, ax + 3, ay, az);
                Line3(canvas, ax - 3, ay, bz, ax + 3, ay, bz);
                break;
            }
            default:
            {
                float ox = (float)f.Offset.X, oy = (float)f.Offset.Y, oz = (float)f.Offset.Z;
                Line3(canvas, ax, ay, az, ax + ox * 1.15f, ay + oy * 1.15f, az + oz * 1.15f);
                Line3(canvas, bx, by, bz, bx + ox * 1.15f, by + oy * 1.15f, bz + oz * 1.15f);
                Line3(canvas, ax + ox, ay + oy, az + oz, bx + ox, by + oy, bz + oz);
                var pa = _pr.P(ax + ox, ay + oy, az + oz);
                var pb = _pr.P(bx + ox, by + oy, bz + oz);
                _text.Color = col.WithAlpha(alpha);
                canvas.DrawCircle(pa, selected ? 3 : 2.2f, _text);
                canvas.DrawCircle(pb, selected ? 3 : 2.2f, _text);
                break;
            }
        }

        var at = _pr.P(FeatureAnchor(f));
        Label(canvas, FeatureText(f), at, selected || !f.InTolerance ? new SKColor(0x10, 0x12, 0x14) : col,
            selected || !f.InTolerance ? col : new SKColor(0x15, 0x17, 0x1A, 0xD8));
    }
}
