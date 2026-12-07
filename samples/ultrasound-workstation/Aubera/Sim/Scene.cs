using System;
using System.Collections.Generic;

namespace Aubera.Sim;

public enum TexKind : byte { Fine, Mottled, Fibre }

/// <summary>Acoustic material. Echo is a linear amplitude (1 = full white before gain).</summary>
public struct Mat
{
    public float Echo;      // mean backscatter amplitude
    public float Atten;     // 1 = soft tissue, 0 = clear fluid (posterior enhancement), >6 = shadowing
    public TexKind Tex;
    public float TexAmt;    // depth of the low-frequency texture modulation
    public float TexScale;  // texels per cm
    public float Fx, Fy;    // fibre direction on the body surface
    public float Septa;     // bright specular streaks between fibres
    public float Aniso;     // loss of echo when the beam is not perpendicular to the fibres
    public float Reverb;    // > 0: gas-like ring-down below the surface
}

/// <summary>One beam of the virtual transducer, in world and in image-plane coordinates.</summary>
public struct Beam
{
    public float Ox, Oy, Oz, Dx, Dy, Dz;   // world origin and unit direction
    public float Pox, Poz, Pdx, Pdz;       // the same in plane coordinates (lateral, depth)
    public float R0, Dr;                   // first sample range and sample spacing, cm
    public float Sx, Sy, Sz;               // Doppler direction (steered for linear arrays)
}

/// <summary>Anatomical primitive: an ellipsoid (Kind 0) or an elliptic tube along an arbitrary axis (Kind 1).</summary>
public sealed class Prim
{
    public string Name = "";
    public byte Kind;
    public bool Enabled = true;
    public int Mat, WallMat = -1;
    public float Wall;            // wall thickness as a fraction of the radius
    public bool Shell;            // only the wall exists; the inside is see-through
    public float WallSpec = 1f;

    // Flow (Doppler). Direction is a world unit vector; FlowNow is set every frame.
    public int FlowKind;          // 0 none, 1 arterial, 2 venous, 3 diastolic inflow, 4 systolic outflow
    public float FlowSpeed, FlowBase, FlowNow;
    public float Fvx, Fvy, Fvz;

    // Rest geometry
    public float Cx0, Cy0, Cz0, Rx0, Ry0, Rz0;
    // Current geometry
    public float Cx, Cy, Cz, Rx, Ry, Rz;
    public float Irx, Iry, Irz, In2;
    public float Bx, By, Bz, Br2;
    public bool Rot;
    public float M00 = 1, M01, M02, M10, M11 = 1, M12, M20, M21, M22 = 1;

    // Tube: starts at C, runs along U for Len. Ra is the half-width along V, Rb along W.
    public float Ux, Uy = 1, Uz, Vx = 1, Vy, Vz, Wx, Wy, Wz = 1;
    public float Len, InvLen, Taper, AmpV, AmpW, K, Ph, MaxA, MaxB;
    public bool PlateY;           // thin plate whose wide axis is the body y axis (valve leaflets)
    public float Ex0, Ey0, Ez0;   // rest end point

    // Displacement from rest, used so speckle travels with moving tissue
    public float Dx, Dy, Dz, DL, DD;

    // Reference map
    public bool OnMap;
    public uint MapColor = 0x66ADA6BF;

    public void Reset()
    {
        Cx = Cx0; Cy = Cy0; Cz = Cz0; Rx = Rx0; Ry = Ry0; Rz = Rz0;
        if (Kind == 1) SetAxis(Cx0, Cy0, Cz0, Ex0, Ey0, Ez0);
    }

    public void Move(float dx, float dy, float dz) { Cx += dx; Cy += dy; Cz += dz; }

    public void Scale(float sx, float sy, float sz) { Rx *= sx; Ry *= sy; Rz *= sz; }

    public void SetAxis(float ax, float ay, float az, float bx, float by, float bz)
    {
        Cx = ax; Cy = ay; Cz = az;
        float ux = bx - ax, uy = by - ay, uz = bz - az;
        Len = MathF.Sqrt(ux * ux + uy * uy + uz * uz);
        if (Len < 1e-4f) { Len = 1e-4f; ux = 0; uy = 1; uz = 0; }
        InvLen = 1f / Len;
        Ux = ux * InvLen; Uy = uy * InvLen; Uz = uz * InvLen;
        // V = U x Z (horizontal perpendicular), W = U x V
        float vx = Uy, vy = -Ux, vz = 0f;
        float vl = MathF.Sqrt(vx * vx + vy * vy);
        if (PlateY) { vx = 0; vy = 1; vl = 1; }
        else if (vl < 0.05f) { vx = 1; vy = 0; vl = 1; }
        Vx = vx / vl; Vy = vy / vl; Vz = vz;
        Wx = Uy * Vz - Uz * Vy; Wy = Uz * Vx - Ux * Vz; Wz = Ux * Vy - Uy * Vx;
    }

    /// <summary>Derives inverse radii and the bounding sphere after animation.</summary>
    public void Finish()
    {
        Dx = Cx - Cx0; Dy = Cy - Cy0; Dz = Cz - Cz0;
        float w = 1f - Wall; In2 = w * w;
        if (Kind == 0)
        {
            Irx = 1f / Rx; Iry = 1f / Ry; Irz = 1f / Rz;
            float m = MathF.Max(Rx, MathF.Max(Ry, Rz));
            Bx = Cx; By = Cy; Bz = Cz; Br2 = m * m;
        }
        else
        {
            Irx = 1f / Rx; Irz = 1f / Rz;
            float grow = 1f + MathF.Max(0f, Taper);
            MaxA = Rx * grow + MathF.Abs(AmpV); MaxB = Rz * grow + MathF.Abs(AmpW);
            float h = Len * 0.5f;
            Bx = Cx + Ux * h; By = Cy + Uy * h; Bz = Cz + Uz * h;
            float br = h + MathF.Max(MaxA, MaxB);
            Br2 = br * br;
        }
    }
}

/// <summary>Tissue layer under the skin. Its top boundary undulates with smooth noise.</summary>
public sealed class Layer
{
    public float Z, Amp, Kx = 5f, Ky = 5f, Ox, Oy;
    public int Mat;
    public float Line, LineSpec;
}

/// <summary>Polyline drawn on the anatomical reference map (body-surface coordinates, cm).</summary>
public sealed class Landmark
{
    public float[] Pts = Array.Empty<float>();
    public bool Closed, Fill, Dotted;
    public float Weight = 1f;
}

public sealed unsafe class Scene
{
    public string Key = "", Title = "", Window = "";
    public Mat[] Mats = Array.Empty<Mat>();
    public Layer[] Layers = Array.Empty<Layer>();
    public Prim[] Prims = Array.Empty<Prim>();
    public Landmark[] Landmarks = Array.Empty<Landmark>();
    public Action<Scene, double>? Animate;
    public double HeartRate = 66, RespRate = 14;
    public float Cardiac, Resp;      // phases 0..1
    public float Pulse;              // arterial pressure pulse 0..1
    public float Custom;             // scene-specific phase (swallow, arm rotation)

    // Reference map window on the body surface and probe travel limits
    public float MapX0 = -5, MapX1 = 5, MapY0 = -5, MapY1 = 5;

    // Per-frame context set by the engine
    public float Lx, Ly, Lz, Cx, Cy, Cz;     // lateral axis and central depth axis of the plane
    public float SpOffX, SpOffZ, Ks = 30f;
    public float RevK = 26f, RevDecay = 0.97f;
    float[] _attF = Array.Empty<float>();

    public Prim? Find(string name)
    {
        foreach (var p in Prims) if (p.Name == name) return p;
        return null;
    }

    public static float ArterialPulse(float ph, float diastolic)
    {
        float s;
        if (ph < 0.09f) { float q = MathF.Sin(ph / 0.09f * 1.5708f); s = q * q; }
        else s = MathF.Exp(-(ph - 0.09f) / 0.115f);
        float d = ph - 0.43f;
        s += 0.10f * MathF.Exp(-d * d / 0.0022f);
        return diastolic + (1f - diastolic) * s;
    }

    /// <summary>Advances physiology and prepares every primitive for tracing at time t (seconds).</summary>
    public void BeginFrame(double t)
    {
        double c = t * HeartRate / 60.0, r = t * RespRate / 60.0;
        Cardiac = (float)(c - Math.Floor(c));
        Resp = (float)(r - Math.Floor(r));
        Pulse = ArterialPulse(Cardiac, 0f);
        foreach (var p in Prims) p.Reset();
        Animate?.Invoke(this, t);
        float venous = 0.72f + 0.28f * MathF.Sin(Resp * 6.2832f) + 0.12f * MathF.Sin(Cardiac * 12.566f);
        foreach (var p in Prims)
        {
            p.Finish();
            p.FlowNow = p.FlowKind switch
            {
                1 => p.FlowSpeed * ArterialPulse(Cardiac, p.FlowBase),
                2 => p.FlowSpeed * venous,
                3 => p.FlowSpeed * Inflow(Cardiac),
                4 => p.FlowSpeed * Outflow(Cardiac),
                _ => 0f,
            };
        }
    }

    /// <summary>Diastolic filling: early E wave then the atrial A wave.</summary>
    public static float Inflow(float ph)
    {
        float e = ph - 0.50f, a = ph - 0.90f;
        return MathF.Exp(-e * e / 0.0032f) + 0.62f * MathF.Exp(-a * a / 0.0016f);
    }

    /// <summary>Systolic ejection.</summary>
    public static float Outflow(float ph)
    {
        if (ph < 0.04f || ph > 0.36f) return 0f;
        float q = (ph - 0.04f) / 0.32f;
        return MathF.Sin(q * 3.1416f) * (1.15f - 0.4f * q);
    }

    /// <summary>Sets the plane basis used for speckle tracking and the attenuation step factors.</summary>
    public void SetContext(float lx, float ly, float lz, float cx, float cy, float cz,
        float px, float py, float pz, float ks, float dr, float cAtt)
    {
        Lx = lx; Ly = ly; Lz = lz; Cx = cx; Cy = cy; Cz = cz; Ks = ks;
        SpOffX = px * lx + py * ly + pz * lz;
        SpOffZ = px * cx + py * cy + pz * cz;
        if (_attF.Length != Mats.Length) _attF = new float[Mats.Length];
        for (int i = 0; i < Mats.Length; i++)
            _attF[i] = MathF.Exp(-(Mats[i].Atten - 1f) * dr * cAtt);
        RevDecay = MathF.Exp(-dr * 1.15f);
        foreach (var p in Prims)
        {
            p.DL = p.Dx * lx + p.Dy * ly + p.Dz * lz;
            p.DD = p.Dx * cx + p.Dy * cy + p.Dz * cz;
        }
    }

    /// <summary>
    /// Marches one beam through the anatomy. Writes mean echo, specular echo, a speckle texture
    /// index and (optionally) the axial flow velocity for each of ns samples.
    /// </summary>
    public void TraceBeam(in Beam b, int ns, float* echo, float* spec, ushort* sp, float* flow, bool wantFlow)
    {
        var prims = Prims; var mats = Mats; var layers = Layers; var attF = _attF;
        int np = prims.Length;
        int* act = stackalloc int[np + 1];
        int nAct = 0;
        float segLen = b.R0 + b.Dr * ns;
        for (int i = 0; i < np; i++)
        {
            var p = prims[i];
            if (!p.Enabled) continue;
            float wx = p.Bx - b.Ox, wy = p.By - b.Oy, wz = p.Bz - b.Oz;
            float t = wx * b.Dx + wy * b.Dy + wz * b.Dz;
            if (t < 0f) t = 0f; else if (t > segLen) t = segLen;
            float ex = wx - b.Dx * t, ey = wy - b.Dy * t, ez = wz - b.Dz * t;
            if (ex * ex + ey * ey + ez * ez <= p.Br2) act[nAct++] = i;
        }

        int nL = layers.Length;
        float sh = 1f, rev = 0f, revR = 0f;
        float ks = Ks, spx = SpOffX, spz = SpOffZ;

        fixed (float* sm = Tex.Smooth, fb = Tex.Fibre)
        {
            for (int j = 0; j < ns; j++)
            {
                float r = b.R0 + b.Dr * j;
                float x = b.Ox + b.Dx * r, y = b.Oy + b.Dy * r, z = b.Oz + b.Dz * r;
                int mat = -1;
                float s = 0f, fl = 0f;
                bool wallHit = false;
                Prim? hp = null;

                for (int a = nAct - 1; a >= 0; a--)
                {
                    var p = prims[act[a]];
                    float px = x - p.Cx, py = y - p.Cy, pz = z - p.Cz;
                    float d2;
                    if (p.Kind == 0)
                    {
                        float lx, ly, lz;
                        if (p.Rot)
                        {
                            lx = p.M00 * px + p.M01 * py + p.M02 * pz;
                            ly = p.M10 * px + p.M11 * py + p.M12 * pz;
                            lz = p.M20 * px + p.M21 * py + p.M22 * pz;
                        }
                        else { lx = px; ly = py; lz = pz; }
                        float qx = lx * p.Irx, qy = ly * p.Iry, qz = lz * p.Irz;
                        d2 = qx * qx + qy * qy + qz * qz;
                        if (d2 >= 1f) continue;
                        if (d2 > p.In2 && p.WallMat >= 0)
                        {
                            float nx = qx * p.Irx, ny = qy * p.Iry, nz = qz * p.Irz;
                            float dn;
                            if (p.Rot)
                                dn = nx * (p.M00 * b.Dx + p.M01 * b.Dy + p.M02 * b.Dz)
                                   + ny * (p.M10 * b.Dx + p.M11 * b.Dy + p.M12 * b.Dz)
                                   + nz * (p.M20 * b.Dx + p.M21 * b.Dy + p.M22 * b.Dz);
                            else dn = nx * b.Dx + ny * b.Dy + nz * b.Dz;
                            float c2 = dn * dn / (nx * nx + ny * ny + nz * nz + 1e-9f);
                            mat = p.WallMat; wallHit = true; hp = p;
                            s = mats[mat].Echo * p.WallSpec * (0.14f + 0.86f * c2);
                            break;
                        }
                        if (p.Shell) continue;
                    }
                    else
                    {
                        float sA = px * p.Ux + py * p.Uy + pz * p.Uz;
                        if (sA < 0f || sA > p.Len) continue;
                        float av = px * p.Vx + py * p.Vy + pz * p.Vz;
                        if (av > p.MaxA || av < -p.MaxA) continue;
                        float bw = px * p.Wx + py * p.Wy + pz * p.Wz;
                        if (bw > p.MaxB || bw < -p.MaxB) continue;
                        if (p.K != 0f)
                        {
                            float sn = MathF.Sin(p.K * sA + p.Ph);
                            av -= p.AmpV * sn; bw -= p.AmpW * sn;
                        }
                        float qa = av * p.Irx, qb = bw * p.Irz;
                        if (p.Taper != 0f)
                        {
                            float it = 1f / (1f + p.Taper * sA * p.InvLen);
                            qa *= it; qb *= it;
                        }
                        d2 = qa * qa + qb * qb;
                        if (d2 >= 1f) continue;
                        if (d2 > p.In2 && p.WallMat >= 0)
                        {
                            float na = qa * p.Irx, nb = qb * p.Irz;
                            float dn = na * (p.Vx * b.Dx + p.Vy * b.Dy + p.Vz * b.Dz)
                                     + nb * (p.Wx * b.Dx + p.Wy * b.Dy + p.Wz * b.Dz);
                            float c2 = dn * dn / (na * na + nb * nb + 1e-9f);
                            mat = p.WallMat; wallHit = true; hp = p;
                            s = mats[mat].Echo * p.WallSpec * (0.14f + 0.86f * c2);
                            break;
                        }
                        if (p.Shell) continue;
                    }
                    mat = p.Mat; hp = p;
                    if (wantFlow && p.FlowNow != 0f)
                        fl = -(p.Fvx * b.Sx + p.Fvy * b.Sy + p.Fvz * b.Sz) * p.FlowNow * (1f - d2);
                    break;
                }

                if (mat < 0)
                {
                    int li = 0; float ztop = 0f;
                    for (; li < nL - 1; li++)
                    {
                        var nx = layers[li + 1];
                        float zb = nx.Z;
                        if (nx.Amp != 0f)
                            zb += nx.Amp * (sm[(((int)((x + 100f) * nx.Kx + nx.Ox)) & 255) | ((((int)((y + 100f) * nx.Ky + nx.Oy)) & 255) << 8)] * 2f - 1f);
                        if (z < zb) break;
                        ztop = zb;
                    }
                    var ly = layers[li];
                    mat = ly.Mat;
                    if (z - ztop < ly.Line) s = ly.LineSpec * (0.25f + 0.75f * b.Dz * b.Dz);
                }

                ref Mat m = ref mats[mat];
                float e = wallHit ? m.Echo * 0.3f : m.Echo;
                float ux = x, uy = y, uz = z, dl = 0f, dd = 0f;
                if (hp != null) { ux -= hp.Dx; uy -= hp.Dy; uz -= hp.Dz; dl = hp.DL; dd = hp.DD; }

                if (m.Tex == TexKind.Mottled)
                {
                    int ti = (((int)((ux + 0.61f * uy + 200f) * m.TexScale)) & 255) | ((((int)((uz + 0.37f * uy + 200f) * m.TexScale)) & 255) << 8);
                    e *= 1f + m.TexAmt * (sm[ti] * 2f - 1f);
                }
                else if (m.Tex == TexKind.Fibre)
                {
                    float pf = ux * m.Fx + uy * m.Fy, pg = uy * m.Fx - ux * m.Fy;
                    int ti = (((int)((pf * 1.4f + pg * 14f + 4000f) * m.TexScale)) & 255) | ((((int)((uz + 200f) * m.TexScale)) & 255) << 8);
                    float fv = fb[ti];
                    e *= 1f + m.TexAmt * (fv * 2f - 1f);
                    if (fv > 0.66f) s += (fv - 0.66f) * m.Septa;
                    if (m.Aniso > 0f)
                    {
                        float ca = b.Dx * m.Fx + b.Dy * m.Fy;
                        if (ca < 0f) ca = -ca;
                        float k = 1f - m.Aniso * (ca * 3.2f > 1f ? 1f : ca * 3.2f);
                        e *= k; s *= k;
                    }
                }

                e *= sh; s *= sh;
                if (rev > 0f)
                {
                    float band = 0.5f + 0.5f * MathF.Cos((r - revR) * RevK);
                    band *= band; band *= band;
                    s += rev * band * 0.75f;
                    e += rev * 0.16f;
                    rev *= RevDecay;
                    if (rev < 0.003f) rev = -1f;
                }
                else if (rev == 0f && m.Reverb > 0f && sh > 0.25f) { rev = m.Reverb; revR = r; }

                sh *= attF[mat];
                if (sh > 2.1f) sh = 2.1f;

                echo[j] = e; spec[j] = s;
                float plx = b.Pox + b.Pdx * r - dl + spx, plz = b.Poz + b.Pdz * r - dd + spz;
                sp[j] = (ushort)((((int)(plx * ks + 16384f)) & 255) | ((((int)(plz * ks + 16384f)) & 255) << 8));
                if (wantFlow) flow[j] = fl;
            }
        }
    }
}

/// <summary>Fluent helper used by the scene definitions.</summary>
public sealed class SceneBuilder
{
    readonly List<Mat> _mats = new();
    readonly List<Layer> _layers = new();
    readonly List<Prim> _prims = new();
    readonly List<Landmark> _marks = new();

    public static float Db(float db) => MathF.Pow(10f, db / 20f);

    public int Mat(float db, float atten = 1f, TexKind tex = TexKind.Fine, float amt = 0f, float scale = 8f,
        float fx = 1f, float fy = 0f, float septa = 0f, float aniso = 0f, float reverb = 0f)
    {
        _mats.Add(new Mat { Echo = Db(db), Atten = atten, Tex = tex, TexAmt = amt, TexScale = scale, Fx = fx, Fy = fy, Septa = septa, Aniso = aniso, Reverb = reverb });
        return _mats.Count - 1;
    }

    public Layer Layer(float z, int mat, float amp = 0f, float line = 0f, float lineDb = -12f, float k = 5f)
    {
        var l = new Layer { Z = z, Mat = mat, Amp = amp, Line = line, LineSpec = Db(lineDb), Kx = k, Ky = k * 0.8f, Ox = _layers.Count * 37.3f, Oy = _layers.Count * 71.9f };
        _layers.Add(l);
        return l;
    }

    public Prim Ell(string name, float cx, float cy, float cz, float rx, float ry, float rz, int mat,
        int wallMat = -1, float wall = 0f, bool shell = false, uint map = 0)
    {
        var p = new Prim { Name = name, Kind = 0, Mat = mat, WallMat = wallMat, Wall = wall, Shell = shell,
            Cx0 = cx, Cy0 = cy, Cz0 = cz, Rx0 = rx, Ry0 = ry, Rz0 = rz, OnMap = map != 0, MapColor = map };
        _prims.Add(p);
        return p;
    }

    public Prim Tube(string name, float ax, float ay, float az, float bx, float by, float bz, float ra, float rb, int mat,
        int wallMat = -1, float wall = 0f, uint map = 0)
    {
        var p = new Prim { Name = name, Kind = 1, Mat = mat, WallMat = wallMat, Wall = wall,
            Cx0 = ax, Cy0 = ay, Cz0 = az, Ex0 = bx, Ey0 = by, Ez0 = bz, Rx0 = ra, Ry0 = ra, Rz0 = rb, OnMap = map != 0, MapColor = map };
        _prims.Add(p);
        return p;
    }

    /// <summary>Rotates an ellipsoid about the depth (z) axis by deg, then about the lateral axis by tiltDeg.</summary>
    public static Prim Rotate(Prim p, float deg, float tiltDeg = 0f)
    {
        float a = deg * MathF.PI / 180f, t = tiltDeg * MathF.PI / 180f;
        float ca = MathF.Cos(a), sa = MathF.Sin(a), ct = MathF.Cos(t), st = MathF.Sin(t);
        // world -> local = Rx(-t) * Rz(-a)
        p.Rot = true;
        p.M00 = ca; p.M01 = sa; p.M02 = 0;
        p.M10 = -sa * ct; p.M11 = ca * ct; p.M12 = st;
        p.M20 = sa * st; p.M21 = -ca * st; p.M22 = ct;
        return p;
    }

    public static Prim Flow(Prim p, int kind, float speed, float baseLevel = 0f, float dx = 0, float dy = 0, float dz = 0)
    {
        p.FlowKind = kind; p.FlowSpeed = speed; p.FlowBase = baseLevel;
        if (p.Kind == 1 && dx == 0 && dy == 0 && dz == 0)
        {
            float ux = p.Ex0 - p.Cx0, uy = p.Ey0 - p.Cy0, uz = p.Ez0 - p.Cz0;
            float l = MathF.Sqrt(ux * ux + uy * uy + uz * uz);
            dx = ux / l; dy = uy / l; dz = uz / l;
        }
        float n = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
        if (n > 0) { p.Fvx = dx / n; p.Fvy = dy / n; p.Fvz = dz / n; }
        return p;
    }

    public void Mark(float[] pts, bool closed = false, bool fill = false, bool dotted = false, float weight = 1f)
        => _marks.Add(new Landmark { Pts = pts, Closed = closed, Fill = fill, Dotted = dotted, Weight = weight });

    public Scene Build(string key, string title, string window, float x0, float x1, float y0, float y1,
        double hr, double rr, Action<Scene, double>? animate)
    {
        var s = new Scene
        {
            Key = key, Title = title, Window = window, Mats = _mats.ToArray(), Layers = _layers.ToArray(),
            Prims = _prims.ToArray(), Landmarks = _marks.ToArray(), Animate = animate,
            MapX0 = x0, MapX1 = x1, MapY0 = y0, MapY1 = y1, HeartRate = hr, RespRate = rr,
        };
        foreach (var p in s.Prims) { p.Reset(); p.Finish(); }
        return s;
    }
}
