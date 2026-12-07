using System;

namespace Lumenscope.Engine;

/// <summary>What a tissue generator reports for one point: how much of each simulated dye-binding material is there.</summary>
public struct Stains
{
    public float H;     // basophilic / chromatin (haematoxylin-binding)
    public float E;     // eosinophilic protein (cytoplasm, collagen, muscle, red cells, keratin)
    public float Col;   // fraction of E that is collagen (trichrome blue)
    public float Rbc;   // fraction of E that is red cells
    public float Pas;   // periodic-acid–Schiff reactive carbohydrate
    public float Dab;   // illustrative immunohistochemistry target
    public Compartment Comp;
}

/// <summary>Descriptive tissue compartments used by the analysis workspace. Geometry labels only, never a diagnosis.</summary>
public enum Compartment : byte
{
    Glass, Epithelium, Stroma, Space, Vascular, Muscle, Neural, Adipose, Keratin, Lymphoid, Parenchyma, Glomerulus, WhiteMatter, Count
}

public static class CompartmentInfo
{
    public static string Name(Compartment c) => c switch
    {
        Compartment.Epithelium => "Epithelium",
        Compartment.Stroma => "Connective tissue",
        Compartment.Space => "Lumen & air space",
        Compartment.Vascular => "Vessels & blood",
        Compartment.Muscle => "Muscle",
        Compartment.Neural => "Neural layers",
        Compartment.Adipose => "Adipose",
        Compartment.Keratin => "Keratin",
        Compartment.Lymphoid => "Lymphoid aggregate",
        Compartment.Parenchyma => "Parenchyma",
        Compartment.Glomerulus => "Glomerular tufts",
        Compartment.WhiteMatter => "White matter",
        _ => "Glass"
    };

    public static string Hex(Compartment c) => c switch
    {
        Compartment.Epithelium => "#7E3F6B",
        Compartment.Stroma => "#D9A3A8",
        Compartment.Space => "#EFE3D3",
        Compartment.Vascular => "#B4434F",
        Compartment.Muscle => "#C0697A",
        Compartment.Neural => "#5D4B8C",
        Compartment.Adipose => "#E8D5B5",
        Compartment.Keratin => "#E3A27A",
        Compartment.Lymphoid => "#3F3A78",
        Compartment.Parenchyma => "#A0577A",
        Compartment.Glomerulus => "#6E2F57",
        Compartment.WhiteMatter => "#CDB3C4",
        _ => "#F4EEE4"
    };
}

public enum StainKind { HE, Trichrome, Pas, Ihc }

/// <summary>
/// One stain protocol plus the user's optical adjustments. Colour comes from Beer–Lambert absorbance:
/// each simulated material carries an optical-density vector, the densities add, and the transmitted
/// light is exp(-OD). The same density tiles can therefore be recoloured for any stain without
/// regenerating the geometry.
/// </summary>
public sealed class StainProfile
{
    static int s_nextId;
    public int Id { get; } = ++s_nextId;
    public int Version { get; private set; } = 1;

    public StainKind Kind { get; private set; } = StainKind.HE;
    public float Brightness { get; private set; }      // -1..1
    public float Contrast { get; private set; } = 1f;  // 0.5..1.8
    public float Temperature { get; private set; }     // -1..1 (cool..warm)
    public float Tint { get; private set; }            // -1..1 (green..magenta)
    public float Counterstain { get; private set; } = 1f; // 0..2
    public float Primary { get; private set; } = 1f;      // 0..2

    public event Action? Changed;

    /// <summary>During a stain change, the stain being faded out and the progress 0..1.</summary>
    public StainKind? BlendFrom { get; private set; }
    public float BlendT { get; private set; } = 1f;

    /// <summary>Changes stain with a short dissolve between the two colourings.</summary>
    public void TransitionTo(StainKind kind)
    {
        if (kind == Kind) return;
        BlendFrom = Kind; Kind = kind; BlendT = 0f;
        if (!_animating) { _animating = true; FrameLoop.Tick += Animate; }
        Bump();
        FrameLoop.Wake();
    }

    bool _animating;

    void Animate(double dt)
    {
        BlendT = Math.Min(1f, BlendT + (float)(dt / 0.5));
        if (BlendT >= 1f) { BlendFrom = null; _animating = false; FrameLoop.Tick -= Animate; }
        else FrameLoop.Wake();
        Bump();
    }

    public void Set(StainKind kind) { if (Kind != kind) { Kind = kind; Bump(); } }

    public void SetAdjust(float brightness, float contrast, float temperature, float tint, float counter, float primary)
    {
        Brightness = brightness; Contrast = contrast; Temperature = temperature; Tint = tint;
        Counterstain = counter; Primary = primary;
        Bump();
    }

    public void CopyFrom(StainProfile o)
    {
        Kind = o.Kind; Brightness = o.Brightness; Contrast = o.Contrast; Temperature = o.Temperature;
        Tint = o.Tint; Counterstain = o.Counterstain; Primary = o.Primary;
        Bump();
    }

    void Bump() { Version++; _lut = null; Changed?.Invoke(); }

    StainLut? _lut;
    public StainLut Lut => _lut ??= new StainLut(this);

    public static string Label(StainKind k) => k switch
    {
        StainKind.HE => "H&E",
        StainKind.Trichrome => "Masson's trichrome",
        StainKind.Pas => "PAS",
        _ => "IHC-inspired"
    };
}

/// <summary>Precomputed tables that turn packed densities into BGRA pixels.</summary>
public sealed class StainLut
{
    // Optical density per unit amount, RGB.
    public readonly float[] Hv = new float[3], Ev = new float[3], Cv = new float[3], Rv = new float[3], Pv = new float[3], Dv = new float[3], Base = new float[3];
    public readonly byte[] R = new byte[1024], G = new byte[1024], B = new byte[1024];

    public const float HScale = 1f / 90f, EScale = 1f / 120f;

    public StainLut(StainProfile p)
    {
        S(Base, 0.010f, 0.022f, 0.040f);
        Load(p.Kind, Hv, Ev, Cv, Rv, Pv, Dv);
        if (p.BlendFrom is { } from && p.BlendT < 1f)
        {
            float[] h = new float[3], e = new float[3], c = new float[3], r = new float[3], pv = new float[3], d = new float[3];
            Load(from, h, e, c, r, pv, d);
            float t = p.BlendT * p.BlendT * (3f - 2f * p.BlendT);
            for (int i = 0; i < 3; i++)
            {
                Hv[i] = h[i] + (Hv[i] - h[i]) * t; Ev[i] = e[i] + (Ev[i] - e[i]) * t; Cv[i] = c[i] + (Cv[i] - c[i]) * t;
                Rv[i] = r[i] + (Rv[i] - r[i]) * t; Pv[i] = pv[i] + (Pv[i] - pv[i]) * t; Dv[i] = d[i] + (Dv[i] - d[i]) * t;
            }
        }
        for (int i = 0; i < 3; i++)
        {
            Hv[i] *= p.Counterstain;
            Ev[i] *= p.Primary; Cv[i] *= p.Primary; Rv[i] *= p.Primary; Pv[i] *= p.Primary; Dv[i] *= p.Primary;
        }

        float gainR = 1f + 0.10f * p.Temperature + 0.04f * p.Tint;
        float gainG = 1f - 0.08f * p.Tint;
        float gainB = 1f - 0.12f * p.Temperature + 0.04f * p.Tint;
        Fill(R, gainR, p); Fill(G, gainG, p); Fill(B, gainB, p);
    }

    static void S(float[] v, float r, float g, float b) { v[0] = r; v[1] = g; v[2] = b; }

    static void Load(StainKind kind, float[] Hv, float[] Ev, float[] Cv, float[] Rv, float[] Pv, float[] Dv)
    {
        switch (kind)
        {
            case StainKind.HE:
                S(Hv, 0.66f, 0.92f, 0.30f);
                S(Ev, 0.08f, 0.98f, 0.44f);
                S(Cv, 0.06f, 0.88f, 0.42f);
                S(Rv, 0.08f, 1.10f, 0.98f);
                S(Pv, 0.10f, 0.14f, 0.03f);
                S(Dv, 0, 0, 0);
                break;
            case StainKind.Trichrome:
                S(Hv, 0.74f, 0.86f, 0.80f);
                S(Ev, 0.10f, 1.45f, 0.95f);
                S(Cv, 1.10f, 0.50f, 0.06f);
                S(Rv, 0.05f, 1.35f, 1.30f);
                S(Pv, 0.02f, 0.05f, 0.02f);
                S(Dv, 0, 0, 0);
                break;
            case StainKind.Pas:
                S(Hv, 0.50f, 0.40f, 0.11f);
                S(Ev, 0.02f, 0.13f, 0.06f);
                S(Cv, 0.03f, 0.16f, 0.07f);
                S(Rv, 0.04f, 0.36f, 0.30f);
                S(Pv, 0.26f, 1.20f, 0.24f);
                S(Dv, 0, 0, 0);
                break;
            default:
                S(Hv, 0.42f, 0.36f, 0.12f);
                S(Ev, 0.008f, 0.03f, 0.03f);
                S(Cv, 0.008f, 0.025f, 0.03f);
                S(Rv, 0.03f, 0.09f, 0.12f);
                S(Pv, 0, 0, 0);
                S(Dv, 0.26f, 0.58f, 0.90f);
                break;
        }
    }

    static void Fill(byte[] lut, float gain, StainProfile p)
    {
        for (int i = 0; i < lut.Length; i++)
        {
            float od = i / 128f;
            float t = MathF.Exp(-od) * gain;
            // Mild display encoding: transmitted light is linear, screens are not.
            t = MathF.Pow(Math.Clamp(t, 0f, 1.2f), 0.80f);
            t = (t - 0.5f) * p.Contrast + 0.5f + p.Brightness * 0.22f;
            lut[i] = (byte)Math.Clamp((int)(t * 255f + 0.5f), 0, 255);
        }
    }

    /// <summary>Recolours packed densities (5 bytes per pixel) into premultiplied opaque BGRA.</summary>
    public unsafe void Colourise(byte[] dens, int count, uint* dst)
    {
        float hr = Hv[0] * HScale, hg = Hv[1] * HScale, hb = Hv[2] * HScale;
        fixed (byte* d0 = dens)
        {
            byte* d = d0;
            for (int i = 0; i < count; i++, d += 5)
            {
                float h = d[0], e = d[1] * EScale, pa = d[2] * EScale, da = d[3] * EScale;
                int m = d[4];
                float col = (m >> 4) * (1f / 15f), rbc = (m & 15) * (1f / 15f);
                float er = e * rbc, rest = e - er, ec = rest * col, ep = rest - ec;
                float odR = Base[0] + h * hr + ep * Ev[0] + ec * Cv[0] + er * Rv[0] + pa * Pv[0] + da * Dv[0];
                float odG = Base[1] + h * hg + ep * Ev[1] + ec * Cv[1] + er * Rv[1] + pa * Pv[1] + da * Dv[1];
                float odB = Base[2] + h * hb + ep * Ev[2] + ec * Cv[2] + er * Rv[2] + pa * Pv[2] + da * Dv[2];
                int ir = (int)(odR * 128f); if (ir > 1023) ir = 1023;
                int ig = (int)(odG * 128f); if (ig > 1023) ig = 1023;
                int ib = (int)(odB * 128f); if (ib > 1023) ib = 1023;
                dst[i] = 0xFF000000u | (uint)R[ir] << 16 | (uint)G[ig] << 8 | B[ib];
            }
        }
    }

    /// <summary>Colour of one sample, used for thumbnails and offscreen renders.</summary>
    public uint Colour(in Stains s, bool transparentGlass)
    {
        Span<byte> d = stackalloc byte[5];
        Pack(in s, d);
        float h = d[0], e = d[1] * EScale, pa = d[2] * EScale, da = d[3] * EScale;
        int m = d[4];
        float col = (m >> 4) * (1f / 15f), rbc = (m & 15) * (1f / 15f);
        float er = e * rbc, rest = e - er, ec = rest * col, ep = rest - ec;
        float odR = Base[0] + h * Hv[0] * HScale + ep * Ev[0] + ec * Cv[0] + er * Rv[0] + pa * Pv[0] + da * Dv[0];
        float odG = Base[1] + h * Hv[1] * HScale + ep * Ev[1] + ec * Cv[1] + er * Rv[1] + pa * Pv[1] + da * Dv[1];
        float odB = Base[2] + h * Hv[2] * HScale + ep * Ev[2] + ec * Cv[2] + er * Rv[2] + pa * Pv[2] + da * Dv[2];
        int ir = Math.Min(1023, (int)(odR * 128f)), ig = Math.Min(1023, (int)(odG * 128f)), ib = Math.Min(1023, (int)(odB * 128f));
        uint r = R[ir], g = G[ig], b = B[ib];
        if (!transparentGlass) return 0xFF000000u | r << 16 | g << 8 | b;
        float a = Math.Clamp((odR + odG + odB - (Base[0] + Base[1] + Base[2])) * 2.2f, 0f, 1f);
        uint ai = (uint)(a * 255f);
        return ai << 24 | (uint)(r * a) << 16 | (uint)(g * a) << 8 | (uint)(b * a);
    }

    public static void Pack(in Stains s, Span<byte> d)
    {
        d[0] = (byte)Math.Clamp((int)(s.H * 90f + 0.5f), 0, 255);
        d[1] = (byte)Math.Clamp((int)(s.E * 120f + 0.5f), 0, 255);
        d[2] = (byte)Math.Clamp((int)(s.Pas * 120f + 0.5f), 0, 255);
        d[3] = (byte)Math.Clamp((int)(s.Dab * 120f + 0.5f), 0, 255);
        int col = Math.Clamp((int)(s.Col * 15f + 0.5f), 0, 15);
        int rbc = Math.Clamp((int)(s.Rbc * 15f + 0.5f), 0, 15);
        d[4] = (byte)(col << 4 | rbc);
    }
}
