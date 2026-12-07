using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using static Lumenscope.Engine.Noise;

namespace Lumenscope.Engine;

/// <summary>Sampling context for one pixel.</summary>
public struct Px
{
    public float X, Y;     // world position, µm
    public float Size;     // µm covered by one pixel
    public float Focus;    // focal plane, µm from the section's mid-plane
    public float Detail;   // 0..1 visibility of sub-cellular texture at this resolution and focus
}

/// <summary>
/// A synthetic tissue section. Implementations are pure functions of position: they never store pixels,
/// only a handful of large structures (vessels, glands, follicles) generated once from the specimen seed.
/// </summary>
public abstract class TissueModel
{
    protected readonly uint Seed;
    public float Width { get; }
    public float Height { get; }
    readonly FeatureGrid _features;

    protected TissueModel(uint seed, float width, float height)
    {
        Seed = seed; Width = width; Height = height;
        _features = new FeatureGrid(width, height, 200f);
    }

    protected void AddFeature(Feature f) => _features.Add(f);
    protected IReadOnlyList<Feature> AllFeatures => _features.All;

    /// <summary>Shades one point.</summary>
    public abstract void Sample(ref Px p, out Stains s);

    /// <summary>Tries the specimen's large structures at this point; returns true if one of them owns it.</summary>
    protected bool Features(ref Px p, ref Stains s)
    {
        var list = _features.Query(p.X, p.Y);
        if (list == null) return false;
        for (int i = 0; i < list.Count; i++)
            if (list[i].Shade(ref p, ref s)) return true;
        return false;
    }

    // ───────────────────────── shared histology primitives ─────────────────────────

    /// <summary>How much an explicit structure of the given radius resolves at this pixel size (1 = fully).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Resolve(in Px p, float radius) => Smooth(radius * 1.6f, radius * 0.55f, p.Size);

    /// <summary>
    /// Shades a nucleus. (dirX, dirY) is the unit major axis; aspect &gt;= 1 flattens the minor axis.
    /// z is the nucleus depth in the section: away from the focal plane it softens and loses chromatin detail.
    /// Returns the coverage 0..1.
    /// </summary>
    public static float Nucleus(in Px p, float cx, float cy, float r, float aspect, float dirX, float dirY,
        float chroma, uint h, float z, float nucleolus, ref Stains s)
    {
        float dx = p.X - cx, dy = p.Y - cy;
        float defocus = MathF.Abs(z - p.Focus);
        float soft = MathF.Max(0.26f, p.Size * 0.62f) + defocus * 0.42f;
        float reach = r + soft * 2f + 0.6f;
        if (dx * dx + dy * dy > reach * reach) return 0f;
        float u = dx * dirX + dy * dirY;
        float v = (-dx * dirY + dy * dirX) * aspect;
        float dist = MathF.Sqrt(u * u + v * v);
        float hx = (h & 1023) * 0.37f;
        float wobble = (Value(u / r * 1.7f + hx, v / r * 1.7f, 77u) - 0.5f) * 0.22f
                     + (Value(u / r * 4.1f - hx, v / r * 4.1f, 78u) - 0.5f) * 0.08f * p.Detail;
        float rb = r * (1f + wobble);
        float cov = Smooth(rb + soft, rb - soft, dist);
        if (cov <= 0f) return 0f;

        float t = dist / rb;
        float sharp = p.Detail / (1f + defocus * 0.75f);
        float chrom = Value(p.X * 1.35f + hx, p.Y * 1.35f, 31u) * 0.62f + Value(p.X * 3.1f, p.Y * 3.1f - hx, 32u) * 0.38f;
        float rim = Smooth(0.55f, 0.92f, t) * (1f - Smooth(0.92f, 1.08f, t));
        float dens = 0.62f + (chrom - 0.5f) * 1.05f * sharp + rim * 0.42f * sharp;
        if (nucleolus > 0f)
        {
            float ox = (U3(h) - 0.5f) * r * 0.5f, oy = (U4(h) - 0.5f) * r * 0.5f;
            float nd = MathF.Sqrt((p.X - cx - ox) * (p.X - cx - ox) + (p.Y - cy - oy) * (p.Y - cy - oy));
            float nr = r * 0.2f + soft * 0.35f;
            float nuc = Smooth(nr * 1.25f, nr * 0.45f, nd) * nucleolus;
            dens += nuc * 0.9f * sharp + nuc * 0.25f;
            s.E += nuc * 0.35f * cov;
        }
        float fade = 1f / (1f + defocus * 0.16f);
        float hv = chroma * dens * fade * cov;
        s.H = s.H * (1f - cov) + hv + s.H * cov * 0.15f;
        s.E = s.E * (1f - cov * 0.55f) + cov * 0.10f;
        return cov;
    }

    /// <summary>A red blood cell: a disc with a pale biconcave centre.</summary>
    public static float RedCell(in Px p, float cx, float cy, float r, float z, ref Stains s)
    {
        float dx = p.X - cx, dy = p.Y - cy;
        float defocus = MathF.Abs(z - p.Focus);
        float soft = MathF.Max(0.22f, p.Size * 0.6f) + defocus * 0.3f;
        float d = MathF.Sqrt(dx * dx + dy * dy);
        float cov = Smooth(r + soft, r - soft, d);
        if (cov <= 0f) return 0f;
        float pale = Smooth(r * 0.78f, r * 0.12f, d) * 0.38f * p.Detail / (1f + defocus);
        float dens = (1.05f - pale) / (1f + defocus * 0.1f);
        s.E = s.E * (1f - cov) + dens * cov;
        s.Rbc = s.Rbc * (1f - cov) + cov;
        s.H *= 1f - cov * 0.9f;
        s.Col *= 1f - cov;
        s.Comp = Compartment.Vascular;
        return cov;
    }

    /// <summary>
    /// Fibrous connective tissue: wavy collagen running along the local flow direction (fx, fy),
    /// with clefts between bundles and sparse spindle-shaped fibroblast nuclei.
    /// </summary>
    public static void Stroma(in Px p, float fx, float fy, float density, float coarseness, uint seed, ref Stains s, float fibroblasts = 0.5f)
    {
        float a = p.X * fx + p.Y * fy, b = -p.X * fy + p.Y * fx;
        float bw = b + 22f * Perlin(a * 0.0035f, b * 0.008f, seed + 3) + 5f * Perlin(a * 0.018f, b * 0.03f, seed + 4);
        float k = coarseness;
        // Bundles: long ribbons of collagen of varying density, split by thin white clefts.
        float band = Value(a * 0.0035f * k, bw * 0.040f * k, seed + 5);
        float ribbon = Value(a * 0.011f * k, bw * 0.10f * k, seed + 6);
        float cleftN = MathF.Abs(Perlin(a * 0.004f * k, bw * 0.052f * k, seed + 7));
        float cleft = Smooth(0.075f, 0.0f, cleftN) * (0.55f + 0.45f * Value(a * 0.01f, bw * 0.01f, seed + 8));
        float det = p.Detail;
        float fibril = Value(a * 0.035f, bw * 0.42f, seed + 9) - 0.5f;
        float e = density * (0.62f + 0.42f * (band - 0.5f) + 0.22f * (ribbon - 0.5f) + 0.20f * fibril * det);
        e *= 1f - 0.88f * cleft * Smooth(6f, 1.5f, p.Size);
        s.E = e; s.Col = 0.94f; s.H = 0.03f; s.Pas = 0.05f * density; s.Dab = 0f; s.Rbc = 0f;
        s.Comp = Compartment.Stroma;

        if (fibroblasts > 0f)
        {
            float w = Resolve(p, 2.2f);
            if (w > 0f)
            {
                Worley.Eval(p.X, p.Y, 26f, seed + 11, 0.95f, out var c);
                if (U3(c.H) < fibroblasts)
                {
                    // Align the nucleus with the fibres at its own centre.
                    float jit = (U4(c.H) - 0.5f) * 0.5f;
                    float dx = fx - fy * jit, dy = fy + fx * jit;
                    float n = 1f / MathF.Sqrt(dx * dx + dy * dy);
                    float z = (U(c.H * 31u) - 0.5f) * 5f;
                    Nucleus(p, c.Cx, c.Cy, 5.2f + U2(c.H * 7u) * 2.5f, 4.2f, dx * n, dy * n, 1.15f * w, c.H, z, 0f, ref s);
                }
            }
            s.H += 0.06f * density * fibroblasts * (1f - w);
        }
    }

    /// <summary>Unit direction from a slowly varying angle field.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void Flow(float baseAngle, out float fx, out float fy)
    {
        // A fixed frame: rotating the frame with position would shear the pattern across large coordinates.
        fx = MathF.Cos(baseAngle); fy = MathF.Sin(baseAngle);
    }

    /// <summary>Signed distance to an organic blob outline, positive inside (µm).</summary>
    public static float Blob(float x, float y, float cx, float cy, float rx, float ry, uint seed, float roughness = 1f)
    {
        float nx = (x - cx) / rx, ny = (y - cy) / ry;
        float r = MathF.Sqrt(nx * nx + ny * ny);
        float bound = 1f + Fbm(x * 0.0006f, y * 0.0006f, 3, seed) * 0.16f * roughness
                         + Perlin(x * 0.006f, y * 0.006f, seed + 9) * 0.012f * roughness;
        return (bound - r) * MathF.Min(rx, ry);
    }

    /// <summary>Background cells scattered through loose tissue (lymphocytes, plasma cells).</summary>
    public static void Inflammatory(in Px p, float spacing, float presence, uint seed, ref Stains s)
    {
        float w = Resolve(p, 2.4f);
        if (w <= 0f) { s.H += presence * 0.12f; return; }
        Worley.Eval(p.X, p.Y, spacing, seed, 0.9f, out var c);
        if (U3(c.H) < presence)
        {
            float z = (U4(c.H) - 0.5f) * 5f;
            float r = 2.5f + U2(c.H) * 0.7f;
            float dx = U(c.H * 3u) - 0.5f, dy = U(c.H * 5u) - 0.5f; float n = 1f / MathF.Sqrt(dx * dx + dy * dy + 1e-4f);
            Nucleus(p, c.Cx, c.Cy, r, 1.15f, dx * n, dy * n, 1.35f * w, c.H, z, 0f, ref s);
        }
        s.H += presence * 0.12f * (1f - w);
    }

    public static Stains Glass()
    {
        Stains s = default;
        s.Comp = Compartment.Glass;
        return s;
    }
}

/// <summary>A large structure placed once per specimen (vessel, gland, follicle…).</summary>
public abstract class Feature
{
    public float MinX, MinY, MaxX, MaxY;
    public abstract bool Shade(ref Px p, ref Stains s);
}

/// <summary>Uniform bucket grid so each pixel only tests the few structures near it.</summary>
public sealed class FeatureGrid
{
    readonly float _cell;
    readonly int _nx, _ny;
    readonly List<Feature>?[] _buckets;
    readonly List<Feature> _all = new();
    public IReadOnlyList<Feature> All => _all;

    public FeatureGrid(float w, float h, float cell)
    {
        _cell = cell; _nx = (int)(w / cell) + 2; _ny = (int)(h / cell) + 2;
        _buckets = new List<Feature>?[_nx * _ny];
    }

    public void Add(Feature f)
    {
        _all.Add(f);
        int x0 = Math.Max(0, (int)(f.MinX / _cell)), x1 = Math.Min(_nx - 1, (int)(f.MaxX / _cell));
        int y0 = Math.Max(0, (int)(f.MinY / _cell)), y1 = Math.Min(_ny - 1, (int)(f.MaxY / _cell));
        for (int y = y0; y <= y1; y++)
        for (int x = x0; x <= x1; x++)
            (_buckets[y * _nx + x] ??= new List<Feature>(4)).Add(f);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public List<Feature>? Query(float x, float y)
    {
        int ix = (int)(x / _cell), iy = (int)(y / _cell);
        if ((uint)ix >= (uint)_nx || (uint)iy >= (uint)_ny) return null;
        return _buckets[iy * _nx + ix];
    }
}

public enum VesselKind { Capillary, Venule, Vein, Artery }

/// <summary>A blood vessel cut in cross-section or obliquely.</summary>
public sealed class Vessel : Feature
{
    readonly float _cx, _cy, _r, _wall, _aspect, _ax, _ay, _fill;
    readonly VesselKind _kind;
    readonly uint _seed;

    public Vessel(float cx, float cy, float lumenRadius, VesselKind kind, float aspect, float angle, float fill, uint seed)
    {
        _cx = cx; _cy = cy; _r = lumenRadius; _kind = kind; _aspect = aspect; _fill = fill; _seed = seed;
        _ax = MathF.Cos(angle); _ay = MathF.Sin(angle);
        _wall = kind switch
        {
            VesselKind.Artery => MathF.Max(6f, lumenRadius * 0.55f),
            VesselKind.Vein => MathF.Max(3f, lumenRadius * 0.12f),
            VesselKind.Venule => 2.6f,
            _ => 1.2f
        };
        float ext = (lumenRadius + _wall * 1.8f + 4f) * aspect;
        MinX = cx - ext; MaxX = cx + ext; MinY = cy - ext; MaxY = cy + ext;
    }

    public override bool Shade(ref Px p, ref Stains s)
    {
        float dx = p.X - _cx, dy = p.Y - _cy;
        float u = dx * _ax + dy * _ay, v = (-dx * _ay + dy * _ax) * _aspect;
        float rho = MathF.Sqrt(u * u + v * v);
        float outer = _r + _wall * 1.8f;
        if (rho > outer * 1.15f + 3f) return false;
        float wob = (Noise.Value(p.X * 0.035f, p.Y * 0.035f, _seed) - 0.5f) * _r * 0.18f;
        float r = _r + wob;
        if (rho > r + _wall * 1.8f) return false;

        float tx = -v, ty = u;
        // tangent back to world space
        float wtx = (tx * _ax - ty * _ay / _aspect), wty = (tx * _ay + ty * _ax / _aspect);
        float wn = 1f / MathF.Max(0.001f, MathF.Sqrt(wtx * wtx + wty * wty));
        wtx *= wn; wty *= wn;

        s = default;
        s.Comp = Compartment.Vascular;
        if (rho < r - 0.8f)
        {
            // Lumen: plasma and red cells.
            s.E = 0.07f * _fill; s.Col = 0f;
            if (_fill > 0.05f)
            {
                float w = TissueModel.Resolve(p, 3.6f);
                if (w > 0f)
                {
                    Worley.Eval(p.X, p.Y, 6.6f, _seed + 21, 0.9f, out var c);
                    if (Noise.U3(c.H) < _fill)
                        TissueModel.RedCell(p, c.Cx, c.Cy, 3.4f, (Noise.U4(c.H) - 0.5f) * 4f, ref s);
                }
                s.E += _fill * 0.55f * (1f - w); s.Rbc = MathF.Max(s.Rbc, _fill * (1f - w));
            }
            return true;
        }
        float wr = rho - r;
        if (wr < 1.4f)
        {
            // Endothelium with flattened nuclei.
            s.E = 0.45f; s.Col = 0.2f; s.Pas = 0.35f;
            float w = TissueModel.Resolve(p, 1.6f);
            if (w > 0f)
            {
                Worley.Eval(p.X, p.Y, 22f, _seed + 31, 1f, out var c);
                if (Noise.U3(c.H) < 0.6f)
                    TissueModel.Nucleus(p, c.Cx, c.Cy, 5f, 4.5f, wtx, wty, 1.2f * w, c.H, 0f, 0f, ref s);
            }
            return true;
        }
        if (wr < _wall)
        {
            // Media: circumferential smooth muscle.
            bool artery = _kind == VesselKind.Artery;
            s.E = artery ? 0.72f : 0.52f; s.Col = artery ? 0.18f : 0.65f; s.Pas = 0.08f;
            s.E *= 0.85f + 0.3f * Noise.Value(p.X * 0.5f, p.Y * 0.5f, _seed + 2) * p.Detail;
            float w = TissueModel.Resolve(p, 1.8f);
            if (w > 0f)
            {
                Worley.Eval(p.X, p.Y, 8.5f, _seed + 41, 0.9f, out var c);
                if (Noise.U3(c.H) < (artery ? 0.55f : 0.25f))
                    TissueModel.Nucleus(p, c.Cx, c.Cy, 4.6f, 4.8f, wtx, wty, 1.15f * w, c.H, (Noise.U4(c.H) - 0.5f) * 4f, 0f, ref s);
            }
            s.Comp = Compartment.Vascular;
            if (artery && wr < 2.4f) { s.Pas += 0.3f; s.E += 0.25f; } // internal elastic lamina
            return true;
        }
        // Adventitia
        float fade = 1f - Noise.Smooth(_wall * 1.2f, _wall * 1.8f, wr);
        s.E = 0.55f * fade + 0.2f; s.Col = 0.95f; s.H = 0.04f;
        s.Comp = Compartment.Stroma;
        return fade > 0.3f;
    }
}

/// <summary>A ring of cuboidal or columnar epithelium around a lumen (duct, tubule, sweat gland).</summary>
public sealed class Gland : Feature
{
    public float Cx, Cy, Outer, Lumen;
    public int Cells;
    public float NucR = 3.2f, Chroma = 1.15f, Cyto = 0.45f, BrushPas, CytoPas, CytoDab, NucDab, Aspect = 1.35f;
    public float Basal = 0.62f;
    readonly uint _seed;
    readonly float _sx, _sy;

    public Gland(float cx, float cy, float outer, float lumen, uint seed, float squash = 1f, float angle = 0f)
    {
        Cx = cx; Cy = cy; Outer = outer; Lumen = lumen; _seed = seed;
        Cells = Math.Max(5, (int)(MathF.PI * 2f * (outer + lumen) * 0.5f / 7.5f));
        _sx = MathF.Cos(angle); _sy = MathF.Sin(angle);
        _squash = squash;
        float ext = outer * MathF.Max(1f, squash) + 4f;
        MinX = cx - ext; MaxX = cx + ext; MinY = cy - ext; MaxY = cy + ext;
    }
    readonly float _squash;

    public override bool Shade(ref Px p, ref Stains s)
    {
        float dx = p.X - Cx, dy = p.Y - Cy;
        float u = dx * _sx + dy * _sy, v = (-dx * _sy + dy * _sx) * _squash;
        float rho = MathF.Sqrt(u * u + v * v);
        float wob = (Noise.Value(p.X * 0.05f, p.Y * 0.05f, _seed) - 0.5f) * Outer * 0.12f;
        float outer = Outer + wob;
        if (rho > outer + 1.6f) return false;
        s = default;
        if (rho > outer - 0.9f)
        {
            s.E = 0.42f; s.Col = 0.7f; s.Pas = 0.85f; s.Comp = Compartment.Stroma; // basement membrane
            return true;
        }
        float lumen = Lumen * (1f + (Noise.Value(p.X * 0.08f, p.Y * 0.08f, _seed + 1) - 0.5f) * 0.25f);
        if (rho < lumen)
        {
            s.Comp = Compartment.Space;
            float edge = lumen - rho;
            if (BrushPas > 0 && edge < 1.8f) { s.Pas = BrushPas * (1f - edge / 1.8f); s.E = 0.35f * (1f - edge / 1.8f); s.Comp = Compartment.Epithelium; }
            return true;
        }
        s.Comp = Compartment.Epithelium;
        float ang = MathF.Atan2(v, u);
        float f = (ang / (MathF.PI * 2f) + 0.5f) * Cells + Noise.U(_seed) * Cells;
        int k = (int)MathF.Floor(f);
        float fr = f - k;
        float arc = MathF.Min(fr, 1f - fr) * (MathF.PI * 2f * rho / Cells);
        float gran = Noise.Value(p.X * 0.9f, p.Y * 0.9f, _seed + 5);
        s.E = Cyto * (0.85f + 0.3f * gran * p.Detail);
        s.Pas = CytoPas * (0.6f + 0.6f * gran);
        s.Dab = CytoDab;
        s.H = 0.05f;
        if (arc < 0.5f) { s.E += 0.12f; s.Dab += CytoDab * 0.6f; }
        if (BrushPas > 0f && rho - lumen < 1.6f) s.Pas += BrushPas;

        float w = TissueModel.Resolve(p, NucR);
        uint h = Noise.Hash(k, (int)(_seed & 0xFFFF), _seed);
        float a0 = ((k + 0.5f - Noise.U(_seed) * Cells) / Cells - 0.5f) * MathF.PI * 2f + (Noise.U2(h) - 0.5f) * 0.1f;
        float rn = lumen + (outer - lumen) * (Basal + (Noise.U3(h) - 0.5f) * 0.12f);
        float lu = MathF.Cos(a0) * rn, lv = MathF.Sin(a0) * rn / _squash;
        float ncx = Cx + lu * _sx - lv * _sy, ncy = Cy + lu * _sy + lv * _sx;
        float rdx = ncx - Cx, rdy = ncy - Cy; float rl = 1f / MathF.Max(0.01f, MathF.Sqrt(rdx * rdx + rdy * rdy));
        if (w > 0f)
        {
            float before = s.H;
            float cov = TissueModel.Nucleus(p, ncx, ncy, NucR, Aspect, rdx * rl, rdy * rl, Chroma * w, h, (Noise.U4(h) - 0.5f) * 4f, 0.2f, ref s);
            if (NucDab > 0 && Noise.U(h * 13u) < 0.55f) s.Dab += NucDab * cov;
            if (cov > 0) s.H = Math.Max(s.H, before);
        }
        s.H += 0.18f * Chroma * (1f - w);
        return true;
    }
}
