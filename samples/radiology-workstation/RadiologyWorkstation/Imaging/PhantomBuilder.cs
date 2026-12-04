using System;
using System.Collections.Generic;

namespace RadiologyWorkstation.Imaging;

/// <summary>Parameters of one synthetic acquisition.</summary>
public sealed class PhantomSpec
{
    public int Nx = 256, Ny = 192, Nz = 144;
    public double Sx = 1.5, Sy = 1.5, Sz = 2.5;
    public bool Contrast = true;
    public double NoduleMm = 9.0;
    public uint Seed = 20261127;

    // Landmarks in patient millimetres (x: right to left, y: anterior to posterior, z: superior to inferior).
    public const double NoduleX = -84, NoduleY = -30, NoduleZ = 92;
    public const double CystX = -88, CystY = -22, CystZ = 262;
    public const double CystRadius = 9.5;
    public const double CarinaX = -2, CarinaY = -14, CarinaZ = 98;
    public const double AortaX = 29, AortaY = 25, AortaZ = 165;
}

/// <summary>
/// Builds a synthetic thorax and upper abdomen CT volume procedurally. Anatomy is painted in
/// order with hard edges, then noise and a small in-plane blur give partial-volume edges and
/// correlated grain. Nothing here is derived from real patient data.
/// </summary>
public sealed class PhantomBuilder
{
    private enum Clip { None, Wall, Cavity, Abdomen, Thorax, Lung, Equal }

    private const double Yc = -6;          // centre of the trunk, mm
    private const double BodyExp = 2.4;    // superellipse exponents
    private const double CavExp = 2.3;

    private static readonly double[] Tz = { 0, 30, 80, 140, 220, 300, 360 };
    private static readonly double[] TBx = { 178, 176, 172, 166, 160, 158, 160 };
    private static readonly double[] TBy = { 100, 106, 113, 118, 117, 112, 108 };
    private static readonly double[] TFat = { 12, 12, 13, 14, 15, 17, 18 };
    private static readonly double[] TCx = { 70, 98, 122, 133, 136, 128, 124 };
    private static readonly double[] TCy = { 52, 70, 84, 90, 90, 82, 76 };

    private readonly PhantomSpec _s;
    private readonly int _nx, _ny, _nz;
    private readonly double _sx, _sy, _sz;
    private readonly short[] _d;
    private readonly double[] _bx, _by, _mx, _my, _cx, _cy, _yvb, _vrx, _vry;
    private readonly float[] _bodyHalf, _skinHalf, _muscHalf, _cavHalf;
    private uint _rng;

    private readonly int _huVessel, _huVein, _huLiver, _huSpleen, _huKidney, _huPancreas;

    public Volume Result { get; }

    public PhantomBuilder(PhantomSpec spec)
    {
        _s = spec;
        _nx = spec.Nx; _ny = spec.Ny; _nz = spec.Nz;
        _sx = spec.Sx; _sy = spec.Sy; _sz = spec.Sz;
        Result = new Volume(_nx, _ny, _nz, _sx, _sy, _sz);
        _d = Result.Data;
        _rng = spec.Seed == 0 ? 1u : spec.Seed;

        _huVessel = spec.Contrast ? 300 : 45;
        _huVein = spec.Contrast ? 185 : 42;
        _huLiver = spec.Contrast ? 118 : 58;
        _huSpleen = spec.Contrast ? 128 : 50;
        _huKidney = spec.Contrast ? 190 : 36;
        _huPancreas = spec.Contrast ? 104 : 42;

        _bx = new double[_nz]; _by = new double[_nz]; _mx = new double[_nz]; _my = new double[_nz];
        _cx = new double[_nz]; _cy = new double[_nz]; _yvb = new double[_nz]; _vrx = new double[_nz]; _vry = new double[_nz];
        for (int k = 0; k < _nz; k++)
        {
            double z = Zmm(k);
            _bx[k] = Tab(TBx, z); _by[k] = Tab(TBy, z);
            double fat = Tab(TFat, z);
            _mx[k] = _bx[k] - fat; _my[k] = _by[k] - fat;
            _cx[k] = Tab(TCx, z); _cy[k] = Tab(TCy, z);
        }
        Smooth(_bx); Smooth(_by); Smooth(_mx); Smooth(_my); Smooth(_cx); Smooth(_cy);
        for (int k = 0; k < _nz; k++)
        {
            double z = Zmm(k);
            _yvb[k] = Yc + _by[k] * 0.47;
            _vrx[k] = 15 + 7 * Math.Min(1, z / 340);
            _vry[k] = 12 + 5 * Math.Min(1, z / 340);
        }

        _bodyHalf = new float[_nz * _ny]; _skinHalf = new float[_nz * _ny];
        _muscHalf = new float[_nz * _ny]; _cavHalf = new float[_nz * _ny];
        for (int k = 0; k < _nz; k++)
        {
            for (int j = 0; j < _ny; j++)
            {
                double y = Ymm(j) - Yc;
                int t = k * _ny + j;
                _bodyHalf[t] = (float)Half(_bx[k], _by[k], y, BodyExp);
                _skinHalf[t] = (float)Half(_bx[k] - 2.2, _by[k] - 2.2, y, BodyExp);
                _muscHalf[t] = (float)Half(_mx[k], _my[k], y, BodyExp);
                _cavHalf[t] = (float)Half(_cx[k], _cy[k], y, CavExp);
            }
        }
    }

    // ------------------------------------------------------------------ geometry helpers

    private double Xmm(int i) => (i - _nx / 2.0 + 0.5) * _sx;
    private double Ymm(int j) => (j - _ny / 2.0 + 0.5) * _sy;
    private double Zmm(int k) => (k + 0.5) * _sz;
    private int Ix(double x) => (int)Math.Floor(x / _sx + _nx / 2.0);
    private int Iy(double y) => (int)Math.Floor(y / _sy + _ny / 2.0);
    private int Iz(double z) => (int)Math.Floor(z / _sz);

    private static double Tab(double[] v, double z)
    {
        if (z <= Tz[0]) return v[0];
        for (int i = 1; i < Tz.Length; i++)
        {
            if (z <= Tz[i])
            {
                double t = (z - Tz[i - 1]) / (Tz[i] - Tz[i - 1]);
                return v[i - 1] + (v[i] - v[i - 1]) * t;
            }
        }
        return v[^1];
    }

    private void Smooth(double[] a)
    {
        int w = Math.Max(1, (int)Math.Round(12 / _sz));
        var tmp = new double[a.Length];
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < a.Length; i++)
            {
                double sum = 0; int n = 0;
                for (int q = -w; q <= w; q++)
                {
                    int t = Math.Clamp(i + q, 0, a.Length - 1);
                    sum += a[t]; n++;
                }
                tmp[i] = sum / n;
            }
            Array.Copy(tmp, a, a.Length);
        }
    }

    private static double Half(double rx, double ry, double y, double n)
    {
        double t = Math.Abs(y) / ry;
        if (t >= 1 || rx <= 0) return -1;
        return rx * Math.Pow(1 - Math.Pow(t, n), 1 / n);
    }

    private double At(double[] perSlice, double z)
    {
        double f = z / _sz - 0.5;
        if (f <= 0) return perSlice[0];
        if (f >= _nz - 1) return perSlice[_nz - 1];
        int k = (int)f;
        return perSlice[k] + (perSlice[k + 1] - perSlice[k]) * (f - k);
    }

    /// <summary>Height of the diaphragm (z, mm) above a point of the trunk.</summary>
    private static double Diaphragm(double x, double y)
    {
        double zr = Dome(x, y, -70, Yc - 5, 212, 318, x > -70);
        double zl = Dome(x, y, 70, Yc, 226, 326, x < 70);
        if (x <= -20) return zr;
        if (x >= 20) return zl;
        double w = (x + 20) / 40;
        return zr + (zl - zr) * w;
    }

    private static double Dome(double x, double y, double x0, double y0, double z0, double cap, bool medial)
    {
        double dx = x - x0, dy = y - y0;
        double z = z0 + (medial ? 0.0040 : 0.0178) * dx * dx + (dy > 0 ? 0.0131 : 0.0070) * dy * dy;
        return z > cap ? cap : z;
    }

    private double Rand()
    {
        _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
        return (_rng & 0xFFFFFF) / (double)0x1000000;
    }

    // ------------------------------------------------------------------ painters

    private void Ell(double cx, double cy, double cz, double rx, double ry, double rz, int hu,
        Clip clip = Clip.None, double rotDeg = 0, int eq = 0)
    {
        double rxy = Math.Max(rx, ry);
        int k0 = Math.Max(0, Iz(cz - rz)), k1 = Math.Min(_nz - 1, Iz(cz + rz));
        int j0 = Math.Max(0, Iy(cy - rxy)), j1 = Math.Min(_ny - 1, Iy(cy + rxy));
        int i0 = Math.Max(0, Ix(cx - rxy)), i1 = Math.Min(_nx - 1, Ix(cx + rxy));
        double c = Math.Cos(rotDeg * Math.PI / 180), sn = Math.Sin(rotDeg * Math.PI / 180);
        double irx = 1 / rx, iry = 1 / ry, irz = 1 / rz;
        short v = (short)hu;
        for (int k = k0; k <= k1; k++)
        {
            double z = Zmm(k);
            double dz = (z - cz) * irz;
            double qz = dz * dz;
            if (qz >= 1) continue;
            for (int j = j0; j <= j1; j++)
            {
                double y = Ymm(j);
                double dy = y - cy;
                int row = (k * _ny + j) * _nx;
                float lim = clip == Clip.Wall ? _muscHalf[k * _ny + j]
                    : clip is Clip.Cavity or Clip.Abdomen or Clip.Thorax ? _cavHalf[k * _ny + j] : 0;
                for (int i = i0; i <= i1; i++)
                {
                    double x = Xmm(i);
                    double dx = x - cx;
                    double u = (c * dx + sn * dy) * irx, w = (-sn * dx + c * dy) * iry;
                    if (u * u + w * w + qz >= 1) continue;
                    switch (clip)
                    {
                        case Clip.Wall:
                        case Clip.Cavity:
                            if (Math.Abs(x) >= lim) continue;
                            break;
                        case Clip.Abdomen:
                            if (Math.Abs(x) >= lim - 1 || z < Diaphragm(x, y) + 3) continue;
                            break;
                        case Clip.Thorax:
                            if (Math.Abs(x) >= lim || z >= Diaphragm(x, y)) continue;
                            break;
                        case Clip.Lung:
                            if (_d[row + i] > -500 || _d[row + i] < -940) continue;
                            break;
                        case Clip.Equal:
                            if (_d[row + i] != eq) continue;
                            break;
                    }
                    _d[row + i] = v;
                }
            }
        }
    }

    /// <summary>A tube through a polyline (x, y, z triples), tapering from r0 to r1.</summary>
    private void Tube(int hu, Clip clip, double r0, double r1, params double[] p)
    {
        int n = p.Length / 3;
        double total = 0;
        for (int i = 1; i < n; i++) total += Dist(p, i - 1, i);
        double run = 0;
        for (int i = 1; i < n; i++)
        {
            double len = Dist(p, i - 1, i);
            double rMid = r0 + (r1 - r0) * ((run + len / 2) / total);
            int steps = Math.Max(1, (int)(len / Math.Max(0.7, rMid * 0.4)));
            for (int s = 0; s <= steps; s++)
            {
                double t = s / (double)steps;
                double r = r0 + (r1 - r0) * ((run + len * t) / total);
                Ell(p[(i - 1) * 3] + (p[i * 3] - p[(i - 1) * 3]) * t,
                    p[(i - 1) * 3 + 1] + (p[i * 3 + 1] - p[(i - 1) * 3 + 1]) * t,
                    p[(i - 1) * 3 + 2] + (p[i * 3 + 2] - p[(i - 1) * 3 + 2]) * t,
                    r, r, r, hu, clip, 0, clip == Clip.Equal ? _huLiver : 0);
            }
            run += len;
        }
    }

    private static double Dist(double[] p, int a, int b)
    {
        double dx = p[b * 3] - p[a * 3], dy = p[b * 3 + 1] - p[a * 3 + 1], dz = p[b * 3 + 2] - p[a * 3 + 2];
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }

    private void SliceEll(int k, double cx, double cy, double rx, double ry, int hu, double rotDeg = 0, bool wallOnly = false)
    {
        if (rx <= 0 || ry <= 0) return;
        double rxy = Math.Max(rx, ry);
        int j0 = Math.Max(0, Iy(cy - rxy)), j1 = Math.Min(_ny - 1, Iy(cy + rxy));
        int i0 = Math.Max(0, Ix(cx - rxy)), i1 = Math.Min(_nx - 1, Ix(cx + rxy));
        double c = Math.Cos(rotDeg * Math.PI / 180), sn = Math.Sin(rotDeg * Math.PI / 180);
        short v = (short)hu;
        for (int j = j0; j <= j1; j++)
        {
            double dy = Ymm(j) - cy;
            int row = (k * _ny + j) * _nx;
            float lim = wallOnly ? _muscHalf[k * _ny + j] : float.MaxValue;
            for (int i = i0; i <= i1; i++)
            {
                double x = Xmm(i);
                double dx = x - cx;
                double u = (c * dx + sn * dy) / rx, w = (-sn * dx + c * dy) / ry;
                if (u * u + w * w >= 1 || Math.Abs(x) >= lim) continue;
                _d[row + i] = v;
            }
        }
    }

    // ------------------------------------------------------------------ build

    /// <summary>Runs the build in small steps, yielding progress from 0 to 1 so the caller can stay responsive.</summary>
    public IEnumerable<double> Build()
    {
        Array.Fill(_d, (short)-1000);
        yield return 0.01;

        // Base layers: table, skin, fat, muscle wall, then the cavity classified as lung, mediastinum or abdomen.
        for (int k = 0; k < _nz; k++)
        {
            BaseSlice(k);
            if ((k & 7) == 7) yield return 0.02 + 0.22 * k / _nz;
        }

        Paraspinal();
        yield return 0.26;
        Mediastinum();
        yield return 0.34;
        LungDetail();
        yield return 0.42;
        AbdomenA();
        yield return 0.48;
        AbdomenB();
        yield return 0.54;

        for (int k = 0; k < _nz; k++)
        {
            SpineSlice(k);
            SternumAndScapulaSlice(k);
            if ((k & 15) == 15) yield return 0.54 + 0.08 * k / _nz;
        }
        for (int pass = 0; pass < 2; pass++)
        {
            for (int rib = 1; rib <= 12; rib++)
            {
                Rib(rib, pass);
                if ((rib & 3) == 0) yield return 0.62 + 0.10 * (pass * 12 + rib) / 24.0;
            }
        }

        // Noise, in-plane blur and the scout projection.
        var scout = new double[_nx * _nz];
        var tmp = new int[_nx * _ny];
        for (int k = 0; k < _nz; k++)
        {
            FinishSlice(k, tmp, scout);
            if ((k & 3) == 3) yield return 0.72 + 0.26 * k / _nz;
        }
        BuildScout(scout);
        yield return 1.0;
    }

    private void BaseSlice(int k)
    {
        double z = Zmm(k);
        double yvb = _yvb[k];
        double medHalf = z < 70 ? 30 + 8 * z / 70 : z < 120 ? 38 - 4 * (z - 70) / 50 : z < 150 ? 34 - 12 * (z - 120) / 30 : Math.Max(16, 22 - 6 * (z - 150) / 50);
        double cyHalf = _cy[k];
        for (int j = 0; j < _ny; j++)
        {
            int t = k * _ny + j;
            int row = t * _nx;
            double y = Ymm(j);

            // Scanner couch: a shallow cradle under the back.
            for (int i = 0; i < _nx; i++)
            {
                double x = Xmm(i);
                if (Math.Abs(x) > 188) continue;
                double dyT = y - (115.5 - 0.0008 * x * x);
                if (dyT >= 0 && dyT < 12) _d[row + i] = (short)(dyT < 1.5 || dyT >= 10.5 ? 260 : -790);
            }

            float hb = _bodyHalf[t];
            if (hb <= 0) continue;
            float hs = _skinHalf[t], hm = _muscHalf[t], hc = _cavHalf[t];
            int i0 = Math.Max(0, Ix(-hb) + 1), i1 = Math.Min(_nx - 1, Ix(hb) - 1);
            for (int i = i0; i <= i1; i++)
            {
                double x = Xmm(i);
                double ax = Math.Abs(x);
                if (ax >= hb) continue;
                int hu;
                if (ax >= hs) hu = 30;                 // skin
                else if (ax >= hm) hu = -105;          // subcutaneous fat
                else if (ax >= hc) hu = 48;            // chest and abdominal wall
                else
                {
                    double zd = Diaphragm(x, y);
                    if (z < zd)
                    {
                        hu = -90;                      // mediastinal fat
                        double yn = (y - (Yc - 10)) / cyHalf;
                        double med = medHalf * (yn < 0 ? Math.Max(0.12, 1 - 1.05 * yn * yn) : 1 - 0.45 * yn * yn);
                        double px = x / 36, py = (y - (yvb + 8)) / 31;
                        if (Math.Abs(x - 3) > med
                            && z > 14 + 0.010 * ((ax - 45) * (ax - 45) + (y - Yc - 10) * (y - Yc - 10))
                            && px * px + py * py > 1)
                        {
                            hu = (int)(-866 + 0.35 * (y - Yc));
                            if (Math.Abs(z - (145 - y)) < 1.3) hu += 105;   // oblique fissure
                        }
                    }
                    else if (z < zd + 3) hu = 52;      // diaphragm
                    else hu = -102;                    // intra-abdominal fat
                }
                _d[row + i] = (short)hu;
            }
        }
    }

    private void Paraspinal()
    {
        for (int k = 0; k < _nz; k++)
        {
            double y = _yvb[k];
            SliceEll(k, 0, y + 16, 44, 32, 50, 0, true);
            SliceEll(k, -29, y + _vry[k] + 15, 23, 17, 56, 12, true);
            SliceEll(k, 29, y + _vry[k] + 15, 23, 17, 56, -12, true);
        }
    }

    private void Mediastinum()
    {
        const Clip T = Clip.Thorax;
        int soft = 46;

        // Oesophagus, trachea and main bronchi.
        Tube(40, T, 6.5, 6.5, 4, -4, 0, 6, 4, 100, 12, 6, 200, 14, 2, 236);
        Tube(62, T, 10.5, 10, 0, -22, 0, 0, -18, 60, PhantomSpec.CarinaX, PhantomSpec.CarinaY, PhantomSpec.CarinaZ);
        Tube(62, T, 7.6, 6.6, PhantomSpec.CarinaX, PhantomSpec.CarinaY, PhantomSpec.CarinaZ, -28, -6, 118, -40, -2, 127);
        Tube(62, T, 7.4, 6.4, PhantomSpec.CarinaX, PhantomSpec.CarinaY, PhantomSpec.CarinaZ, 20, -8, 116, 40, -2, 129);
        Tube(-995, T, 8.5, 8, 0, -22, -4, 0, -18, 60, PhantomSpec.CarinaX, PhantomSpec.CarinaY, PhantomSpec.CarinaZ);
        Tube(-990, T, 5.6, 4.6, PhantomSpec.CarinaX, PhantomSpec.CarinaY, PhantomSpec.CarinaZ, -28, -6, 118, -42, -2, 128);
        Tube(-990, T, 5.4, 4.4, PhantomSpec.CarinaX, PhantomSpec.CarinaY, PhantomSpec.CarinaZ, 20, -8, 116, 42, -2, 130);

        // Heart: pericardial envelope, myocardium, then the four chambers.
        Ell(22, -38, 178, 62, 47, 51, soft, T, -25);
        Ell(48, -30, 185, 34, 30, 38, _s.Contrast ? 118 : 50, T, -30);
        Ell(48, -30, 185, 25, 21, 29, _s.Contrast ? 320 : 44, T, -30);
        Ell(6, -58, 186, 31, 15, 30, _s.Contrast ? 235 : 43, T, -20);
        Ell(12, -2, 151, 27, 16, 20, _s.Contrast ? 300 : 44, T);
        Ell(-28, -32, 168, 20, 22, 28, _s.Contrast ? 215 : 42, T);

        // Aorta: ascending, arch, descending thoracic and abdominal.
        Tube(_huVessel, Clip.Cavity, 16, 10.5,
            -6, -32, 152, -14, -40, 115, -8, -44, 90, 8, -44, 75, 26, -20, 70, 32, 2, 74, 30, 18, 86,
            30, 22, 105, PhantomSpec.AortaX, PhantomSpec.AortaY, PhantomSpec.AortaZ, 22, 24, 232, 13, 16, 292, 10, 13, 362);
        // Arch branches.
        Tube(_huVessel, T, 6.5, 6, -4, -40, 76, -18, -30, 25, -26, -28, -2);
        Tube(_huVessel, T, 4.6, 4.4, 12, -36, 70, 14, -28, -2);
        Tube(_huVessel, T, 5.6, 5.2, 26, -14, 68, 34, -16, 25, 48, -20, -2);
        // Pulmonary trunk and arteries.
        Tube(_s.Contrast ? 280 : 44, T, 14, 12.5, 18, -52, 152, 12, -40, 126, 4, -22, 115);
        Tube(_s.Contrast ? 280 : 44, T, 10, 8.5, 4, -22, 115, -20, -12, 118, -42, -2, 124);
        Tube(_s.Contrast ? 280 : 44, T, 10, 8.5, 4, -22, 115, 22, -6, 109, 42, 4, 119);
        // Systemic veins.
        Tube(_huVein, T, 9.5, 9.5, -36, -24, 60, -36, -22, 150);
        Tube(_huVein, T, 6.5, 7, 40, -38, 5, 10, -46, 45, -34, -28, 62);
        Tube(_huVein, T, 7, 7.5, -40, -32, -2, -36, -26, 62);
    }

    private void LungDetail()
    {
        // Solid pulmonary nodule, slightly lobulated.
        double r = _s.NoduleMm / 2;
        Ell(PhantomSpec.NoduleX, PhantomSpec.NoduleY, PhantomSpec.NoduleZ, r, r, r, 38, Clip.Lung);
        Ell(PhantomSpec.NoduleX + r * 0.55, PhantomSpec.NoduleY - r * 0.35, PhantomSpec.NoduleZ + r * 0.2, r * 0.62, r * 0.62, r * 0.62, 38, Clip.Lung);

        for (int side = -1; side <= 1; side += 2)
        {
            double hx = side * 44, hy = -2, hz = 127;
            Branch(hx, hy, hz, side * 0.50, -0.25, -0.82, 44, 4.6, 8, side);   // upper lobe
            Branch(hx, hy, hz, side * 0.62, 0.50, -0.60, 38, 3.9, 7, side);
            Branch(hx, hy, hz, side * 0.80, -0.20, -0.35, 36, 3.6, 7, side);
            Branch(hx, hy, hz, side * 0.72, -0.66, 0.18, 42, 4.0, 8, side);    // middle lobe / lingula
            Branch(hx, hy, hz, side * 0.90, 0.15, 0.10, 36, 3.6, 7, side);
            Branch(hx, hy, hz, side * 0.50, 0.25, 0.82, 50, 4.8, 8, side);     // lower lobe
            Branch(hx, hy, hz, side * 0.34, 0.74, 0.58, 46, 4.2, 8, side);
            Branch(hx, hy, hz, side * 0.84, 0.12, 0.52, 44, 3.9, 7, side);
            // Peripheral vessels: short twigs pointing away from the hilum, all through the lung.
            for (int n = 0; n < 650; n++)
            {
                double px = side * (22 + 110 * Rand()), py = Yc - 85 + 170 * Rand(), pz = 22 + 280 * Rand();
                double vx = px - hx, vy = py - hy, vz = pz - hz;
                double vl = Math.Sqrt(vx * vx + vy * vy + vz * vz) + 1;
                Branch(px, py, pz, vx / vl + Rand() - 0.5, vy / vl + Rand() - 0.5, vz / vl + Rand() - 0.5,
                    9 + 16 * Rand(), 0.55 + 0.75 * Rand(), 2, side);
            }
        }
    }

    private void Branch(double x, double y, double z, double dx, double dy, double dz, double len, double r, int depth, int side)
    {
        double n = Math.Sqrt(dx * dx + dy * dy + dz * dz);
        dx /= n; dy /= n; dz /= n;
        int steps = (int)(len / 0.9) + 1;
        int target = _s.Contrast ? 170 : 42;
        for (int s = 0; s <= steps; s++)
        {
            double t = s / (double)steps;
            double rr = r * (1 - 0.22 * t);
            VesselDot(x + dx * len * t, y + dy * len * t, z + dz * len * t, rr, target);
            // Segmental bronchus running beside the larger arteries.
            if (r > 3.2 && s % 2 == 0)
                Ell(x + dx * len * t + side * 0.2 * rr - dy * rr * 1.9, y + dy * len * t + dx * rr * 1.9, z + dz * len * t, rr * 0.62, rr * 0.62, rr * 0.62, -960, Clip.Lung);
        }
        if (depth <= 0 || r < 0.30) return;
        double ex = x + dx * len, ey = y + dy * len, ez = z + dz * len;
        int kids = Rand() < 0.25 ? 3 : 2;
        for (int c = 0; c < kids; c++)
        {
            double spread = 0.38 + 0.42 * Rand();
            double qx = Rand() - 0.5, qy = Rand() - 0.5, qz = Rand() - 0.5;
            // Bias growth outwards so branches fan towards the pleura.
            Branch(ex, ey, ez, dx + qx * 2 * spread + side * 0.10, dy + qy * 2 * spread, dz + qz * 2 * spread,
                len * (0.70 + 0.2 * Rand()), r * (0.68 + 0.12 * Rand()), depth - 1, side);
        }
    }

    private void VesselDot(double x, double y, double z, double r, int target)
    {
        double scale = r >= 1.1 ? 1 : (r / 1.1) * (r / 1.1);
        short hu = (short)(-860 + (target + 860) * scale);
        double rr = Math.Max(r, 0.01);
        int k0 = Iz(z - rr), k1 = Iz(z + rr), j0 = Iy(y - rr), j1 = Iy(y + rr), i0 = Ix(x - rr), i1 = Ix(x + rr);
        int kc = Iz(z), jc = Iy(y), ic = Ix(x);
        for (int k = k0; k <= k1; k++)
        {
            if (k < 0 || k >= _nz) continue;
            for (int j = j0; j <= j1; j++)
            {
                if (j < 0 || j >= _ny) continue;
                for (int i = i0; i <= i1; i++)
                {
                    if (i < 0 || i >= _nx) continue;
                    double ddx = Xmm(i) - x, ddy = Ymm(j) - y, ddz = Zmm(k) - z;
                    bool centre = k == kc && j == jc && i == ic;
                    if (!centre && ddx * ddx + ddy * ddy + ddz * ddz > rr * rr) continue;
                    int idx = (k * _ny + j) * _nx + i;
                    short cur = _d[idx];
                    if (cur < -500 && cur > -940 && hu > cur) _d[idx] = hu;
                }
            }
        }
    }

    private void AbdomenA()
    {
        const Clip A = Clip.Abdomen;
        // Liver: right lobe, medial segment and left lobe.
        Ell(-62, 8, 285, 72, 86, 78, _huLiver, A);
        Ell(-25, -30, 268, 50, 44, 46, _huLiver, A);
        Ell(5, -48, 262, 62, 30, 34, _huLiver, A);
        // Hepatic veins draining towards the cava, and portal branches.
        int hv = _s.Contrast ? 178 : 50, pv = _s.Contrast ? 196 : 48;
        Tube(hv, Clip.Equal, 4.6, 2.2, -24, 16, 234, -52, 24, 250, -92, 34, 272);
        Tube(hv, Clip.Equal, 4.2, 2.0, -24, 14, 234, -40, -12, 250, -58, -40, 270);
        Tube(hv, Clip.Equal, 3.8, 1.8, -20, 12, 236, -4, -22, 246, 18, -48, 256);
        Tube(pv, Clip.Equal, 6.5, 4.5, -8, 2, 300, -24, 0, 292, -40, 0, 286);
        Tube(pv, Clip.Equal, 4.5, 1.8, -40, 0, 286, -64, 14, 284, -96, 28, 290);
        Tube(pv, Clip.Equal, 4.2, 1.6, -40, 0, 286, -62, -22, 292, -90, -40, 300);
        Tube(pv, Clip.Equal, 3.8, 1.6, -40, 0, 286, -22, -28, 274, 4, -50, 266);
        // Simple hepatic cyst and gallbladder.
        Ell(PhantomSpec.CystX, PhantomSpec.CystY, PhantomSpec.CystZ, PhantomSpec.CystRadius, PhantomSpec.CystRadius, PhantomSpec.CystRadius, 6);
        Ell(-40, -44, 314, 13, 15, 22, 11, A);
        // Stomach with an air-fluid level (patient supine).
        Ell(52, -38, 262, 48, 34, 40, 46, A);
        StomachContent(52, -38, 262, 44, 30, 36);
        // Spleen.
        Ell(98, 40, 268, 30, 50, 52, _huSpleen, A);
        // Inferior vena cava.
        Tube(_s.Contrast ? 160 : 40, Clip.Cavity, 11, 10.5, -22, 22, 204, -24, 20, 280, -22, 15, 362);
    }

    private void StomachContent(double cx, double cy, double cz, double rx, double ry, double rz)
    {
        int k0 = Math.Max(0, Iz(cz - rz)), k1 = Math.Min(_nz - 1, Iz(cz + rz));
        int j0 = Math.Max(0, Iy(cy - ry)), j1 = Math.Min(_ny - 1, Iy(cy + ry));
        int i0 = Math.Max(0, Ix(cx - rx)), i1 = Math.Min(_nx - 1, Ix(cx + rx));
        for (int k = k0; k <= k1; k++)
        {
            double z = Zmm(k);
            for (int j = j0; j <= j1; j++)
            {
                double y = Ymm(j);
                for (int i = i0; i <= i1; i++)
                {
                    double x = Xmm(i);
                    double u = (x - cx) / rx, v = (y - cy) / ry, w = (z - cz) / rz;
                    if (u * u + v * v + w * w >= 1) continue;
                    int idx = (k * _ny + j) * _nx + i;
                    if (_d[idx] != 46) continue;
                    _d[idx] = (short)(y < cy - 9 ? -985 : 22);
                }
            }
        }
    }

    private void AbdomenB()
    {
        const Clip A = Clip.Abdomen;
        // Pancreas.
        Ell(22, 2, 300, 48, 11, 13, _huPancreas, A, 12);
        Ell(-26, 2, 312, 18, 15, 22, _huPancreas, A);
        // Kidneys with sinus fat and collecting system.
        for (int side = -1; side <= 1; side += 2)
        {
            double kx = side * 71, kz = side < 0 ? 322 : 312;
            Ell(kx, 51, kz, 25, 23, 50, _huKidney, A, side * 20);
            Ell(kx - side * 10, 46, kz, 12, 10, 30, -55, A, side * 20);
            Ell(kx - side * 12, 45, kz, 5.5, 4.5, 17, _s.Contrast ? 60 : 20, A, side * 20);
            // Renal artery and vein.
            Tube(_huVessel, A, 3.2, 2.8, side * 14, 16, kz - 2, side * 40, 34, kz, kx - side * 14, 44, kz);
            Tube(_s.Contrast ? 170 : 40, A, 4.2, 3.6, side < 0 ? -30 : -14, 14, kz + 6, side * 38, 28, kz + 5, kx - side * 14, 42, kz + 4);
        }
        // Psoas muscles.
        Tube(56, A, 11, 17, -27, 45, 286, -40, 43, 364);
        Tube(56, A, 11, 17, 27, 45, 286, 40, 43, 364);
        // Coeliac trunk and superior mesenteric artery.
        Tube(_huVessel, A, 4, 3, 12, 8, 288, 10, -10, 290, -6, -20, 286);
        Tube(_huVessel, A, 4, 3.2, 11, 6, 304, 10, -12, 316, 8, -18, 362);
        // Colon: hepatic flexure, transverse colon, splenic flexure.
        Bowel(-102, -38, 346, 22, 20, 24, true);
        for (int s = 0; s <= 24; s++)
        {
            double t = s / 24.0;
            double x = -92 + 184 * t, y = -60 - 14 * Math.Sin(Math.PI * t), z = 352 - 22 * t;
            Bowel(x, y, z, 16, 15, 15, s % 5 != 2);
        }
        Bowel(112, -18, 318, 17, 18, 22, true);
        Bowel(114, 6, 340, 16, 17, 22, false);
        // Small bowel loops.
        for (int n = 0; n < 9; n++)
        {
            double x = -48 + 110 * Rand(), y = -44 + 34 * Rand(), z = 332 + 30 * Rand();
            Bowel(x, y, z, 12 + 4 * Rand(), 11 + 4 * Rand(), 13 + 6 * Rand(), false);
        }
    }

    private void Bowel(double cx, double cy, double cz, double rx, double ry, double rz, bool gas)
    {
        Ell(cx, cy, cz, rx, ry, rz, 44, Clip.Abdomen);
        int k0 = Math.Max(0, Iz(cz - rz)), k1 = Math.Min(_nz - 1, Iz(cz + rz));
        int j0 = Math.Max(0, Iy(cy - ry)), j1 = Math.Min(_ny - 1, Iy(cy + ry));
        int i0 = Math.Max(0, Ix(cx - rx)), i1 = Math.Min(_nx - 1, Ix(cx + rx));
        double ix = rx - 2.6, iy = ry - 2.6, iz = rz - 2.6;
        for (int k = k0; k <= k1; k++)
        {
            for (int j = j0; j <= j1; j++)
            {
                for (int i = i0; i <= i1; i++)
                {
                    double u = (Xmm(i) - cx) / ix, v = (Ymm(j) - cy) / iy, w = (Zmm(k) - cz) / iz;
                    if (u * u + v * v + w * w >= 1) continue;
                    int idx = (k * _ny + j) * _nx + i;
                    if (_d[idx] != 44) continue;
                    _d[idx] = (short)(gas && v < 0.15 ? -960 : gas ? 55 + (int)(40 * Rand()) : 24);
                }
            }
        }
    }

    private void SpineSlice(int k)
    {
        double z = Zmm(k);
        bool lumbar = z >= 280;
        double period = lumbar ? 31 : 23.5;
        double discT = lumbar ? 6.5 : 4.0;
        double pos = lumbar ? (z - 280) % period : (z + 2) % period;
        bool disc = pos < discT;
        double f = (pos - discT) / (period - discT);
        double rx = _vrx[k], ry = _vry[k], y0 = _yvb[k];
        double canalY = y0 + ry + 7.5;
        bool arch = !disc && f > 0.15;

        // Posterior arch (pedicles and laminae), or ligament at the level of the foramina.
        SliceEll(k, 0, canalY, 15, 12.5, arch ? 980 : 52);
        if (arch) SliceEll(k, 0, canalY, 12.6, 10.4, 420);

        if (disc)
        {
            SliceEll(k, 0, y0, rx - 0.5, ry - 0.5, 88);
        }
        else
        {
            double waist = 1 - 0.07 * Math.Sin(Math.PI * f);
            SliceEll(k, 0, y0, rx * waist, ry * waist, 1050);
            bool endplate = f < 0.09 || f > 0.91;
            SliceEll(k, 0, y0, rx * waist - 1.7, ry * waist - 1.7, endplate ? 560 : 235);
        }

        // Thecal sac and spinal cord.
        SliceEll(k, 0, canalY, 9.2, 8.2, 14);
        if (z < 300) SliceEll(k, 0, canalY + 0.5, 4.8, 4.0, 40);

        // Transverse processes.
        if (!disc && f > 0.12 && f < 0.62)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                SliceEll(k, side * (rx + 11), canalY + 3, 13, 5.2, 950, side * 22);
                SliceEll(k, side * (rx + 11), canalY + 3, 11, 3.2, 330, side * 22);
            }
        }
        // Spinous process, which slopes down over the next disc.
        if (disc || f > 0.3)
        {
            SliceEll(k, 0, canalY + 20, 3.8, 10.5, 950);
            SliceEll(k, 0, canalY + 20, 2.0, 8.6, 340);
        }
    }

    private void SternumAndScapulaSlice(int k)
    {
        double z = Zmm(k);
        double ys = Yc - _cy[k] - 6.5;
        if (z >= 28 && z < 78)
        {
            double rx = 27 - 5 * (z - 28) / 50;
            SliceEll(k, 0, ys, rx, 6.6, 900);
            SliceEll(k, 0, ys, rx - 1.7, 4.8, 290);
        }
        else if (z >= 78 && z < 84) SliceEll(k, 0, ys, 17, 5, 130);
        else if (z >= 84 && z < 172)
        {
            double rx = 17 + 3 * (z - 84) / 88;
            SliceEll(k, 0, ys, rx, 5.4, 900);
            SliceEll(k, 0, ys, rx - 1.7, 3.6, 290);
        }
        else if (z >= 172 && z < 190) SliceEll(k, 0, ys, 9 - 4 * (z - 172) / 18, 3.2, 150);

        if (z >= 8 && z < 150)
        {
            double hl = 44 - Math.Max(0, z - 90) * 0.55;
            for (int side = -1; side <= 1; side += 2)
            {
                // Medial border fixed; the blade shortens towards the inferior angle.
                double mxEnd = side * 64, myEnd = 80.6;
                double ux = side * Math.Cos(25 * Math.PI / 180), uy = -Math.Sin(25 * Math.PI / 180);
                double cx = mxEnd + ux * hl, cy = myEnd + uy * hl;
                SliceEll(k, cx, cy, hl, 3.6, 980, -side * 25, true);
                SliceEll(k, cx, cy, hl - 1.6, 1.5, 360, -side * 25, true);
                if (z < 52)
                {
                    double gx = mxEnd + ux * (hl * 2 - 6), gy = myEnd + uy * (hl * 2 - 6);
                    SliceEll(k, gx, gy, 13, 9.5, 980, -side * 25, true);
                    SliceEll(k, gx, gy, 11, 7.5, 300, -side * 25, true);
                }
            }
        }
    }

    private void Rib(int rib, int pass)
    {
        double zHead = 10 + (rib - 1) * 23.5;
        double phiEnd, drop, rise = 0, cartStart = 0.74;
        if (rib == 1) { phiEnd = -60; drop = 30; }
        else if (rib <= 7) { phiEnd = -78; drop = 45 + 5 * rib; rise = rib > 4 ? 6 * (rib - 4) : 0; }
        else if (rib <= 10) { phiEnd = -60 + 10 * (rib - 8); drop = 45 + 5 * rib; rise = 26 + 4 * (rib - 8); }
        else if (rib == 11) { phiEnd = 5; drop = 60; cartStart = 2; }
        else { phiEnd = 35; drop = 40; cartStart = 2; }

        const int steps = 230;
        double e = 2 / CavExp;
        for (int side = -1; side <= 1; side += 2)
        {
            double prevX = 0, prevY = 0, prevZ = 0;
            for (int s = 0; s <= steps; s++)
            {
                double t = s / (double)steps;
                double phi = (78 - t * (78 - phiEnd)) * Math.PI / 180;
                double z = zHead + (t < 0.75 ? drop * Math.Sin(Math.PI / 2 * t / 0.75) : drop - rise * ((t - 0.75) / 0.25));
                if (z < -8 || z > _nz * _sz + 8) continue;
                double rx = At(_cx, z) + 5.5, ry = At(_cy, z) + 5.5;
                double cs = Math.Cos(phi), sn = Math.Sin(phi);
                double x = side * rx * Math.Sign(cs) * Math.Pow(Math.Abs(cs), e);
                double y = Yc + ry * Math.Sign(sn) * Math.Pow(Math.Abs(sn), e);
                bool cartilage = t > cartStart;
                if (s == 0)
                {
                    // Neck of the rib, from the vertebral body out to the angle.
                    int kz = Math.Clamp(Iz(z), 0, _nz - 1);
                    double hx = side * (_vrx[kz] + 3), hy = _yvb[kz] + _vry[kz] + 3;
                    for (int q = 0; q < 14; q++)
                    {
                        double w = q / 14.0;
                        StampRib(hx + (x - hx) * w, hy + (y - hy) * w, z, false, pass);
                    }
                }
                else if (Math.Abs(x - prevX) + Math.Abs(y - prevY) + Math.Abs(z - prevZ) < 0.9 && s != steps) continue;
                StampRib(x, y, z, cartilage, pass);
                prevX = x; prevY = y; prevZ = z;
            }
        }
    }

    private void StampRib(double x, double y, double z, bool cartilage, int pass)
    {
        if (pass == 0) Ell(x, y, z, 4.1, 4.1, 6.6, cartilage ? 132 : 1120);
        else if (!cartilage) Ell(x, y, z, 2.3, 2.3, 4.7, 390);
    }

    private void FinishSlice(int k, int[] tmp, double[] scout)
    {
        int n = _nx * _ny;
        int off = k * n;
        // Noise (triangular distribution), stronger through the dense upper abdomen.
        double sigma = 21 + 6 * Math.Min(1, Math.Max(0, (Zmm(k) - 200) / 80));
        double amp = sigma * 2.45;
        for (int i = 0; i < n; i++)
        {
            _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
            double a = (_rng & 0xFFFF) / 65536.0;
            double b = ((_rng >> 16) & 0xFFFF) / 65536.0;
            tmp[i] = _d[off + i] + (int)((a + b - 1) * amp);
        }
        // Separable 1-2-1 blur in x, then y.
        for (int y = 0; y < _ny; y++)
        {
            int r = y * _nx;
            int prev = tmp[r];
            for (int x = 0; x < _nx - 1; x++)
            {
                int cur = tmp[r + x];
                tmp[r + x] = (prev + 2 * cur + tmp[r + x + 1]) >> 2;
                prev = cur;
            }
        }
        for (int x = 0; x < _nx; x++)
        {
            int prev = tmp[x];
            for (int y = 0; y < _ny - 1; y++)
            {
                int cur = tmp[y * _nx + x];
                tmp[y * _nx + x] = (prev + 2 * cur + tmp[(y + 1) * _nx + x]) >> 2;
                prev = cur;
            }
        }
        for (int y = 0; y < _ny; y++)
        {
            for (int x = 0; x < _nx; x++)
            {
                int v = tmp[y * _nx + x];
                if (v < -1024) v = -1024; else if (v > 3071) v = 3071;
                _d[off + y * _nx + x] = (short)v;
                if (v > -900) scout[k * _nx + x] += v + 1000;
            }
        }
    }

    private void BuildScout(double[] acc)
    {
        double max = 1;
        for (int i = 0; i < acc.Length; i++) if (acc[i] > max) max = acc[i];
        var sc = new short[acc.Length];
        for (int i = 0; i < acc.Length; i++)
            sc[i] = (short)(-1000 + 2000 * Math.Pow(acc[i] / max, 0.85));
        Result.Scout = sc;
    }
}
