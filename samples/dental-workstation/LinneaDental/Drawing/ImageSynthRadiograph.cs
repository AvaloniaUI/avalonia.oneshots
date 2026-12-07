using System;
using System.Collections.Generic;
using LinneaDental.Models;

namespace LinneaDental.Drawing;

/// <summary>
/// The radiographic half of the synthesiser: a panoramic view and bitewings in greyscale. Teeth are
/// rasterised from analytic outlines (crown, enamel cap, dentine, pulp, roots) with soft edges; denser
/// material is brighter, as on a radiograph.
/// </summary>
public static partial class ImageSynth
{
    // Brightness of materials before grain. Air is close to black and metal close to white.
    private const float SoftTissue = 0.085f;
    private const float BoneTone = 0.285f;
    private const float DentineTone = 0.60f;
    private const float CrownDentineTone = 0.67f;
    private const float EnamelTone = 0.865f;
    private const float CompositeTone = 0.80f;
    private const float MetalTone = 0.975f;
    private const float GuttaTone = 0.93f;

    private struct Placement
    {
        public int Fdi;
        public float Cx, EdgeY, Sx, Sy;
        public int Dir, Flip;
    }

    private static float[] _colLx = new float[256];
    private static float[] _colTop = new float[256];
    private static readonly float[] RootHw = new float[3];
    private static readonly float[] RootAx = new float[3];
    private static readonly float[] RootCanal = new float[3];
    private static readonly float[] RootS = new float[3];

    // ───────────────────────────── Panoramic ─────────────────────────────

    private static byte[] Panoramic(int w, int h, ToothState[] teeth, ImageAsset image)
    {
        var lum = new float[w * h];
        var seed = image.Seed;
        var placements = Place(ImageKind.Panoramic, w, h, image.PatientId);
        Crests(placements, teeth, w, out var crestU, out var crestL);

        // Anatomy on a coarse grid: soft tissue, both jaws, sinuses and the nasal cavity.
        const int cell = 3;
        var gw = w / cell + 2;
        var gh = h / cell + 2;
        var baseLow = new float[gw * gh];
        var boneLow = new float[gw * gh];
        var wobble = Hash(seed + 5) * 6.28f;
        var lean = (Hash(seed + 6) - 0.5f) * 0.012f;
        for (var gy = 0; gy < gh; gy++)
        {
            var y = Math.Min(1f, gy * cell / (float)h);
            for (var gx = 0; gx < gw; gx++)
            {
                var px = Math.Min(w - 1, gx * cell);
                var x = px / (float)w;
                var side = x < 0.5f ? 1f : -1f;
                var xm = Math.Min(x, 1f - x);
                var u = (x - 0.5f) / 0.37f;
                var cu = crestU[px] / h;
                var cl = crestL[px] / h;
                var mottle = Sample(Soft, x * 46f + seed % 97, y * 23f + seed % 53);
                var drift = Sample(Soft, x * 13f + seed % 61, y * 7f + seed % 43);

                // Soft tissue, a little denser through the middle where the tongue lies.
                var v = SoftTissue + 0.04f * Step(0f, 0.25f, xm) + 0.015f * mottle
                        + 0.055f * MathF.Exp(-Sq((y - 0.44f) / 0.22f)) * Step(0.06f, 0.2f, xm);
                var bone = 0f;

                // Maxilla, above the upper alveolar crest, rounding off behind the last molar.
                var back = 0.108f + 0.07f * Sq(Sat((cu - y) / 0.36f)) + 0.012f * drift;
                var maxilla = Step(cu + 0.014f, cu - 0.014f, y) * Step(back - 0.016f, back + 0.016f, xm);
                v = Lerp(v, BoneTone - 0.04f + 0.03f * mottle + 0.045f * Step(cu - 0.22f, cu, y), maxilla);
                bone = maxilla;

                // Maxillary sinuses: darker, irregular, with a fine bright floor.
                var es = Sq((xm - 0.28f) / 0.118f) + Sq((y - 0.115f - lean * side) / 0.1f) + 0.22f * drift;
                var sinus = Step(1.25f, 0.6f, es);
                v = Lerp(v, 0.125f + 0.02f * mottle, sinus * 0.8f);
                bone *= 1f - 0.8f * sinus;
                v += 0.04f * MathF.Exp(-Sq((es - 1f) / 0.17f)) * Step(0.08f, 0.17f, y);

                // Nasal cavity with its septum and conchae, and the floor of the nose running across.
                var en = Sq((x - 0.5f) / 0.082f) + Sq((y - 0.05f) / 0.17f) + 0.15f * drift;
                var nasal = Step(1.2f, 0.6f, en);
                v = Lerp(v, 0.12f, nasal * 0.75f);
                bone *= 1f - 0.75f * nasal;
                var septum = x - 0.5f - 0.006f * MathF.Sin(y * 30f + wobble);
                v += 0.06f * MathF.Exp(-Sq(septum / 0.0045f)) * Step(0.235f, 0.17f, y);
                v += 0.035f * MathF.Exp(-(Sq((MathF.Abs(x - 0.5f) - 0.037f) / 0.018f) + Sq((y - 0.1f) / 0.06f)));
                v += 0.045f * MathF.Exp(-Sq((y - (0.218f - 0.05f * u * u)) / 0.012f)) * Step(0.38f, 0.28f, MathF.Abs(x - 0.5f));

                // Mandible: the body under the lower teeth, rising into the ramus, coronoid process and condyle.
                var border = 0.915f - 0.105f * u * u + 0.006f * drift;
                var lean2 = xm + (y - 0.45f) * 0.05f;
                var coronoid = 0.2f + Sq((lean2 - 0.112f) / 0.024f) * 0.1f;
                var condyle = 0.12f + Sq((lean2 - 0.028f) / 0.038f) * 0.1f;
                var ramusTop = Math.Min(Math.Min(coronoid, condyle), 0.31f);
                var top = Lerp(ramusTop, cl, Step(0.112f, 0.152f, lean2));
                var mand = Step(top - 0.012f, top + 0.012f, y) * Step(border + 0.012f, border - 0.012f, y);
                var ramus = 1f - Step(0.1f, 0.155f, xm);
                var tone = BoneTone * (1f - 0.2f * ramus) + 0.035f * mottle + 0.04f * Step(cl, cl + 0.22f, y);
                v = Lerp(v, tone, mand);
                bone = Math.Max(bone, mand * (1f - 0.4f * ramus));
                // Dense cortical bone along the lower border, and a fainter line along the ramus.
                v += 0.19f * MathF.Exp(-Sq((border - y - 0.021f) / 0.0135f)) * mand;
                v += 0.045f * MathF.Exp(-Sq((y - top - 0.015f) / 0.011f)) * ramus * mand;
                // The canal that runs under the molar roots.
                var canalY = cl + 0.215f + 0.03f * MathF.Abs(u);
                v -= 0.028f * MathF.Exp(-Sq((y - canalY) / 0.012f)) * mand * Step(0.1f, 0.16f, xm) * Step(0.37f, 0.3f, xm);
                // Chin, and the faint ghost of the spine through the middle of the film.
                v += 0.04f * MathF.Exp(-Sq((x - 0.5f) / 0.07f)) * Step(0.74f, 0.86f, y) * mand;
                v += 0.04f * MathF.Exp(-Sq((x - 0.5f) / 0.11f)) * (0.35f + 0.65f * y);

                // Crestal bone is a little denser.
                v += 0.03f * MathF.Exp(-Sq((y - cl - 0.009f) / 0.009f)) * mand * (1f - ramus);
                v += 0.025f * MathF.Exp(-Sq((cu - 0.009f - y) / 0.009f)) * maxilla;

                baseLow[gy * gw + gx] = v;
                boneLow[gy * gw + gx] = bone * (0.72f + 0.28f * mottle);
            }
        }

        // Upsample the anatomy and lay cancellous bone texture over it.
        var mmPerPx = 129.4f / (0.74f * w);
        var texel = mmPerPx / 0.125f;
        var ca = MathF.Cos(0.31f) * texel;
        var sa = MathF.Sin(0.31f) * texel;
        var ox = seed % 251;
        var oy = seed / 251 % 251;
        var rowBase = new float[gw];
        var rowBone = new float[gw];
        for (var y = 0; y < h; y++)
        {
            var gyf = y / (float)cell;
            var gy = (int)gyf;
            var fy = gyf - gy;
            var r0 = gy * gw;
            var r1 = Math.Min(gh - 1, gy + 1) * gw;
            for (var gx = 0; gx < gw; gx++)
            {
                rowBase[gx] = baseLow[r0 + gx] + (baseLow[r1 + gx] - baseLow[r0 + gx]) * fy;
                rowBone[gx] = boneLow[r0 + gx] + (boneLow[r1 + gx] - boneLow[r0 + gx]) * fy;
            }
            var o = y * w;
            for (var x = 0; x < w; x++)
            {
                var gx = x / cell;
                var fx = (x - gx * cell) / (float)cell;
                var b = rowBase[gx] + (rowBase[gx + 1] - rowBase[gx]) * fx;
                var m = rowBone[gx] + (rowBone[gx + 1] - rowBone[gx]) * fx;
                if (m > 0.01f)
                {
                    var tx = (int)(x * ca - y * sa) + ox;
                    var ty = (int)(x * sa + y * ca) + oy;
                    b += m * 0.05f * Trabecular[(ty & TileMask) * TileSize + (tx & TileMask)];
                }
                lum[o + x] = b;
            }
        }

        foreach (var p in placements)
            RadioTooth(lum, w, h, GeomOf(p.Fdi), teeth[p.Fdi], p, image.PatientId * 7919 + p.Fdi * 131);

        SideMarker(lum, w, h, 'R', 0.03f, 0.88f);
        Soften(lum, w, h);
        return Develop(lum, w, h, seed, 0.3f);
    }

    // ───────────────────────────── Bitewing ─────────────────────────────

    private static byte[] Bitewing(int w, int h, ToothState[] teeth, ImageAsset image)
    {
        var lum = new float[w * h];
        var seed = image.Seed;
        var kind = image.Kind;
        var placements = Place(kind, w, h, image.PatientId);

        // The neighbours just outside the film: part of a canine at one edge, part of a wisdom tooth at the other.
        var (upperRow, lowerRow) = ImageLayout.Rows(kind);
        var all = new List<Placement>(placements);
        foreach (var row in new[] { upperRow, lowerRow })
        {
            for (var side = -1; side <= 1; side += 2)
            {
                var edge = side < 0 ? row[0] : row[^1];
                if (Teeth.Neighbour(edge, side) is not { } n) continue;
                var ep = placements.Find(p => p.Fdi == edge);
                var eg = GeomOf(edge);
                var ng = GeomOf(n);
                all.Add(new Placement
                {
                    Fdi = n, Sx = ep.Sx, Sy = ep.Sy, Dir = ep.Dir, EdgeY = ep.EdgeY,
                    Flip = Teeth.IsPatientRight(n) ? -1 : 1,
                    Cx = ep.Cx + side * (eg.W + ng.W) * 0.5f * ep.Sx
                });
            }
        }
        Crests(all, teeth, w, out var crestU, out var crestL);

        var scale = placements[0].Sx;
        var texel = 1f / (scale * 0.14f);
        var ca = MathF.Cos(0.4f) * texel;
        var sa = MathF.Sin(0.4f) * texel;
        float ox = seed % 251, oy = seed / 251 % 251;
        var cort = 0.55f * scale;
        for (var y = 0; y < h; y++)
        {
            var o = y * w;
            var yn = y / (float)h;
            for (var x = 0; x < w; x++)
            {
                var du = crestU[x] - y;
                var dl = y - crestL[x];
                var dist = Math.Max(du, dl);
                var v = SoftTissue + 0.035f * (1f - MathF.Abs(yn - 0.5f) * 2f);
                if (dist > -1.5f)
                {
                    var bone = Sat(dist / 2.4f + 0.5f);
                    var trab = Sample(Trabecular, x * ca - y * sa + ox, x * sa + y * ca + oy);
                    var crestal = Sat(1f - MathF.Abs(dist - cort) / cort);
                    var tone = BoneTone + 0.02f + 0.06f * trab + 0.075f * crestal + 0.045f * Sat(dist / (7f * scale));
                    v = Lerp(v, tone, bone);
                }
                lum[o + x] = v;
            }
        }

        foreach (var p in all)
            RadioTooth(lum, w, h, GeomOf(p.Fdi), teeth[p.Fdi], p, image.PatientId * 7919 + p.Fdi * 131);

        SideMarker(lum, w, h, kind == ImageKind.BitewingRight ? 'R' : 'L', 0.035f, 0.045f);
        Soften(lum, w, h);
        return Develop(lum, w, h, seed, 0.42f);
    }

    // ───────────────────────────── Placement ─────────────────────────────

    /// <summary>Where each tooth of a radiograph sits in pixels, from the shared image layout.</summary>
    private static List<Placement> Place(ImageKind kind, int w, int h, int patientId)
    {
        var list = new List<Placement>(32);
        var (upperRow, lowerRow) = ImageLayout.Rows(kind);
        foreach (var row in new[] { upperRow, lowerRow })
        {
            foreach (var fdi in row)
            {
                var r = ImageLayout.ToothRegion(kind, fdi);
                if (r.Width <= 0) continue;
                var g = GeomOf(fdi);
                var sx = (float)(r.Width * w) / g.W;
                var sy = sx;
                if (kind == ImageKind.Panoramic)
                {
                    // The whole tooth has to fit between the biting plane and the edge of its region.
                    var room = (float)(r.Height * h) / sx;
                    var length = g.Ch + g.Rl * RootScale(patientId * 7919 + fdi * 131);
                    sy = sx * Math.Min(1f, room * 0.985f / length);
                }
                var upper = Teeth.IsUpper(fdi);
                list.Add(new Placement
                {
                    Fdi = fdi, Sx = sx, Sy = sy,
                    Cx = (float)(r.Center.X * w),
                    EdgeY = (float)((upper ? r.Bottom : r.Y) * h),
                    Dir = upper ? -1 : 1,
                    Flip = Teeth.IsPatientRight(fdi) ? -1 : 1
                });
            }
        }
        return list;
    }

    private static float RootScale(int pseed) => 0.94f + 0.12f * Hash(pseed + 1);

    /// <summary>The alveolar crest (where bone ends, a little short of each tooth's neck) per pixel column, in pixels.</summary>
    private static void Crests(List<Placement> placements, ToothState[] teeth, int w, out float[] upper, out float[] lower)
    {
        upper = new float[w];
        lower = new float[w];
        var hasU = new bool[w];
        var hasL = new bool[w];
        foreach (var p in placements)
        {
            var g = GeomOf(p.Fdi);
            var st = teeth[p.Fdi];
            var gone = st.Missing && !st.Implant;
            // Behind the last standing tooth the jaws close towards each other; elsewhere a gap keeps its height.
            var behind = gone;
            for (var n = Teeth.Neighbour(p.Fdi, Teeth.IsPatientRight(p.Fdi) ? -1 : 1); behind && n is { } t; n = Teeth.Neighbour(t, Teeth.IsPatientRight(t) ? -1 : 1))
                behind = teeth[t].Missing && !teeth[t].Implant;
            var depth = (behind ? 2.2f : g.Ch + (gone ? 2.4f : 1.7f)) * p.Sy;
            var y = p.EdgeY + p.Dir * depth;
            var x0 = Math.Max(0, (int)MathF.Floor(p.Cx - g.W * 0.5f * p.Sx));
            var x1 = Math.Min(w - 1, (int)MathF.Ceiling(p.Cx + g.W * 0.5f * p.Sx));
            for (var x = x0; x <= x1; x++)
            {
                if (p.Dir < 0) { upper[x] = y; hasU[x] = true; }
                else { lower[x] = y; hasL[x] = true; }
            }
        }
        Fill(upper, hasU);
        Fill(lower, hasL);
        var radius = Math.Max(1, (int)(placements[0].Sx * 2.2f));
        Box(upper, radius);
        Box(lower, radius);
        Box(upper, radius);
        Box(lower, radius);

        static void Fill(float[] a, bool[] has)
        {
            var first = Array.IndexOf(has, true);
            if (first < 0) return;
            var last = Array.LastIndexOf(has, true);
            for (var i = 0; i < first; i++) a[i] = a[first];
            for (var i = last + 1; i < a.Length; i++) a[i] = a[last];
            for (var i = first + 1; i < last; i++)
                if (!has[i]) a[i] = a[i - 1];
        }

        static void Box(float[] a, int r)
        {
            var src = (float[])a.Clone();
            for (var i = 0; i < a.Length; i++)
            {
                var s = 0f;
                for (var k = -r; k <= r; k++) s += src[Math.Clamp(i + k, 0, a.Length - 1)];
                a[i] = s / (2 * r + 1);
            }
        }
    }

    // ───────────────────────────── One tooth ─────────────────────────────

    private static unsafe void RadioTooth(float[] lum, int w, int h, Geom g, ToothState st, Placement p, int pseed)
    {
        if (st.Missing && !st.Implant) return;
        float tw = g.W, ch = g.Ch;
        var rl = g.Rl * RootScale(pseed);
        var tilt = (Hash(pseed + 2) - 0.5f) * 0.1f;
        var bend = 0.6f + 0.9f * Hash(pseed + 3);
        var gain = 0.97f + 0.06f * Hash(pseed + 4);
        var total = ch + rl;
        var implant = st.Implant;
        var crowned = st.Crown;
        var filled = st.RootCanal && !implant;
        var margin = ch - 0.7f;

        var x0 = Math.Max(0, (int)MathF.Floor(p.Cx - (tw * 0.5f + 2.4f) * p.Sx));
        var x1 = Math.Min(w - 1, (int)MathF.Ceiling(p.Cx + (tw * 0.5f + 2.4f) * p.Sx));
        // No two teeth erupt to quite the same height.
        p.EdgeY += p.Dir * (Hash(pseed + 5) - 0.35f) * 0.45f * p.Sy;
        var ya = p.EdgeY - p.Dir * p.Sy;
        var yb = p.EdgeY + p.Dir * (total + 1f) * p.Sy;
        var y0 = Math.Max(0, (int)MathF.Floor(Math.Min(ya, yb)));
        var y1 = Math.Min(h - 1, (int)MathF.Ceiling(Math.Max(ya, yb)));
        if (x1 < x0 || y1 < y0) return;
        var cols = x1 - x0 + 1;
        if (_colLx.Length < cols)
        {
            _colLx = new float[cols + 64];
            _colTop = new float[cols + 64];
        }
        for (var c = 0; c < cols; c++)
        {
            var lx = (x0 + c + 0.5f - p.Cx) / p.Sx * p.Flip;
            _colLx[c] = lx;
            _colTop[c] = g.Top(lx);
        }
        // Edges ramp over a pixel and a half, or a fifth of a millimetre where the image is large.
        var invAa = Math.Min(Math.Min(p.Sx, p.Sy) / 1.5f, 5f);
        // Inner boundaries (pulp, canals) are softer still.
        var soft = Math.Min(invAa * 0.6f, 1.7f);

        var sM = st.Surface[0];
        var sD = st.Surface[1];
        var sO = st.Surface[2];
        var sB = st.Surface[3];
        var sL = st.Surface[4];
        var restored = !crowned && !implant && (sM ?? sD ?? sO ?? sB ?? sL) is not null;

        // Implant fixture: a threaded, slightly tapered screw with an abutment under the crown.
        var fixTop = ch + 1.0f;
        var fixLen = Math.Min(rl - 1f, 11.5f);
        var fixR = g.Molar ? 2.35f : g.Premolar ? 2.0f : tw < 6.2f ? 1.6f : 1.9f;

        var pulpTop = g.PulpTop * ch;
        var pulpEnd = g.Trunk > 0f ? ch + g.Trunk * 0.62f : ch + 0.001f;
        var roots = g.Roots;
        fixed (float* lp = lum, colLx = _colLx, colTop = _colTop)
        {
            for (var y = y0; y <= y1; y++)
            {
                var ly = (y + 0.5f - p.EdgeY) * p.Dir / p.Sy;
                if (ly < -1f || ly > total + 1f) continue;
                var off = tilt * (ly - ch * 0.4f);
                // Dentine is thickest in the crown and thins towards the root tip; the change is gradual.
                var neck = Smooth((ly - ch + 2.5f) / 5f);
                var dentine = Lerp(CrownDentineTone, DentineTone, neck);
                var rim = Lerp(0.24f, 0.36f, neck);
                var crownRow = ly <= ch;
                var rootRow = !crownRow;
                float hwC = 0f, enamelSide = 0f, pulp = 0f, trunkHw = -1f, fixHw = -1f, fixS = 0f;
                if (crownRow)
                {
                    var t = Sat(ly / ch);
                    hwC = g.CrownHalf(t);
                    enamelSide = g.EnamelSide * (1f - MathF.Pow(t, 1.6f));
                }
                if (ly > pulpTop && ly < pulpEnd)
                {
                    // The pulp chamber: a rounded roof, narrowing a little towards the canals.
                    var q = (ly - pulpTop) / (pulpEnd - pulpTop);
                    pulp = g.PulpHalf * MathF.Sqrt(Sat(q / 0.34f));
                    if (g.Trunk > 0f) pulp *= 1f - 0.34f * Sq(Sat((q - 0.45f) / 0.55f));
                    else pulp = Lerp(pulp, g.CanalHalf, Smooth((q - 0.45f) / 0.55f));
                }
                if (implant)
                {
                    if (ly >= ch - 1.2f && ly < fixTop)
                        fixHw = Lerp(Math.Min(g.Wc * 0.42f, fixR + 0.7f), fixR * 0.82f, (ly - (ch - 1.2f)) / (fixTop - ch + 1.2f));
                    else if (ly >= fixTop && ly <= fixTop + fixLen)
                    {
                        fixS = (ly - fixTop) / fixLen;
                        var body = fixR * (1f - 0.24f * fixS * fixS * fixS);
                        if (fixS > 0.9f) body *= MathF.Sqrt(Math.Max(0f, (1f - fixS) / 0.1f));
                        var phase = ly / 0.85f;
                        phase -= MathF.Floor(phase);
                        fixHw = body + (fixS < 0.92f ? 0.34f * (MathF.Abs(phase - 0.5f) - 0.25f) : 0f);
                    }
                }
                else if (rootRow)
                {
                    var depth = ly - ch;
                    for (var i = 0; i < roots.Length; i++)
                    {
                        var s = depth / (rl * roots[i].Len);
                        if (s > 1.02f)
                        {
                            RootHw[i] = -1f;
                            continue;
                        }
                        if (s < 0f) s = 0f;
                        var taper = 1f - 0.6f * MathF.Pow(s, 2.1f);
                        if (s > 0.86f) taper *= MathF.Sqrt(Math.Max(0f, (1f - s) / 0.14f));
                        RootHw[i] = roots[i].Hw * g.Wc * taper;
                        RootAx[i] = roots[i].Ax0 * g.Wc + roots[i].Drift * bend * MathF.Pow(s, 1.3f);
                        RootCanal[i] = s < 0.94f ? g.CanalHalf * (1f - 0.78f * s) : 0f;
                        RootS[i] = s;
                    }
                    if (g.Trunk > 0f && depth < g.Trunk + 2.5f)
                    {
                        trunkHw = g.Wc * 0.5f * (1f - 0.05f * Math.Max(0f, depth) / g.Trunk);
                    }
                }

                var row = lp + y * w + x0;
                for (var c = 0; c < cols; c++)
                {
                    var lx = colLx[c] - off;
                    var alx = lx < 0f ? -lx : lx;
                    var d = -100f;
                    var which = -1;          // -1 crown, -2 trunk, -3 implant, 0.. a root
                    float d1 = 0f, d2 = 0f;
                    if (crownRow)
                    {
                        d1 = hwC - alx;
                        d2 = ly - colTop[c];
                        d = d1 < d2 ? d1 : d2;
                    }
                    if (fixHw > 0f)
                    {
                        var df = fixHw - alx;
                        if (df > d) { d = df; which = -3; }
                    }
                    else if (rootRow && !implant)
                    {
                        for (var i = 0; i < roots.Length; i++)
                        {
                            if (RootHw[i] <= 0f) continue;
                            var ax = lx - RootAx[i];
                            var dr = RootHw[i] - (ax < 0f ? -ax : ax);
                            // The palatal root of an upper molar lies behind the other two.
                            if (dr > d && (which < 0 || roots[i].Density >= 1f || d < 0f)) { d = dr; which = i; }
                        }
                        if (trunkHw > 0f)
                        {
                            // The furcation between the roots is an arch, not a ledge.
                            var dt = Math.Min(trunkHw - alx, ch + g.Trunk + 1.1f * lx * lx - ly);
                            // Inside the trunk the roots have not separated yet.
                            if (dt > d || dt > 0f) { d = Math.Max(d, dt); which = -2; }
                        }
                    }

                    var cover = d * invAa + 0.5f;
                    if (cover <= 0f)
                    {
                        // The dark line of the periodontal ligament around a natural root.
                        if (rootRow && !implant && d > -0.8f)
                        {
                            var gap = 1f - MathF.Abs(d + 0.26f) / 0.26f;
                            if (gap > 0f) row[c] *= 1f - 0.2f * gap;
                        }
                        continue;
                    }
                    if (cover > 1f) cover = 1f;

                    float val;
                    if (which == -3)
                    {
                        val = MetalTone + 0.01f;
                        if (alx < 0.42f && fixS < 0.5f) val -= 0.06f * Sat((0.42f - alx) * soft);
                    }
                    else if (which >= 0 || which == -2)
                    {
                        float rel, s, density;
                        if (which >= 0)
                        {
                            rel = (lx - RootAx[which]) / RootHw[which];
                            s = RootS[which];
                            density = roots[which].Density;
                        }
                        else
                        {
                            rel = lx / trunkHw;
                            s = 0f;
                            density = 1f;
                        }
                        var shade = 1f - rim + rim * MathF.Sqrt(Math.Max(0f, 1f - rel * rel));
                        val = (dentine - 0.12f * s) * shade * density;
                        if (which >= 0 && RootCanal[which] > 0f)
                        {
                            var ax = lx - RootAx[which];
                            var canal = Sat((RootCanal[which] - (ax < 0f ? -ax : ax)) * soft + 0.5f);
                            if (filled) val = Lerp(val, GuttaTone, Sat(canal * 1.6f) * Step(0.93f, 0.86f, s));
                            else val *= 1f - 0.15f * canal;
                        }
                        if (pulp > 0f)
                        {
                            var chamber = Sat((pulp - alx) * soft + 0.5f);
                            if (filled) val = Lerp(val, 0.87f, chamber);
                            else val *= 1f - 0.21f * chamber;
                        }
                    }
                    else
                    {
                        var rel = alx / hwC;
                        var shade = 1f - rim + rim * MathF.Sqrt(Math.Max(0f, 1f - rel * rel));
                        if ((crowned || implant) && ly < margin)
                            val = MetalTone - 0.03f + 0.035f * shade;
                        else
                        {
                            val = dentine * shade;
                            var e1 = (enamelSide - d1) * 1.8f;
                            var e2 = (g.EnamelTop - d2) * 1.5f;
                            var enamel = Smooth(e1 > e2 ? e1 : e2);
                            if (crowned || implant) enamel = 0f;
                            val = Lerp(val, EnamelTone * (0.9f + 0.1f * shade), enamel);
                            if (pulp > 0f)
                            {
                                var chamber = Sat((pulp - alx) * soft + 0.5f) * Sat((d2 - g.EnamelTop) * 2f);
                                if (filled) val = Lerp(val, 0.87f, chamber);
                                else val *= 1f - 0.21f * chamber;
                            }
                            if (filled && !crowned)
                            {
                                // The access cavity through the biting surface, closed with composite.
                                var access = Sat((0.17f * tw - alx) * soft + 0.5f) * Sat((g.PulpTop * ch + 1f - ly) * 2f);
                                val = Lerp(val, CompositeTone + 0.03f, access);
                            }
                            if (restored)
                                val = Restore(val, g, lx, ly, d2, hwC, sM, sD, sO, sB, sL, pseed + x0 + c + y * 7);
                            if (st.Veneer) val += 0.03f;
                            if (st.Fracture)
                            {
                                var line = MathF.Abs(lx - (-0.22f * tw + (ly / ch) * 0.5f * tw));
                                val *= 1f - 0.4f * Sat(1f - line * 5.5f) * Sat((ch * 0.86f - ly) * 2f);
                            }
                        }
                    }

                    var bg = row[c];
                    var tv = val * gain + 0.035f * (bg - 0.2f);
                    row[c] = bg + (tv - bg) * cover;
                }
            }
        }
    }

    /// <summary>Fillings and carious shadows on the crown of a radiograph.</summary>
    private static float Restore(float val, Geom g, float lx, float ly, float below, float hw,
        Condition? mesial, Condition? distal, Condition? occlusal, Condition? buccal, Condition? lingual, int grain)
    {
        var tw = g.W;
        var ch = g.Ch;
        if (occlusal is { } co)
        {
            if (co == Condition.Caries)
                val *= 1f - 0.5f * Sat((1f - Sq(lx / (0.2f * tw)) - Sq((below - 2.5f) / 1.35f)) * 1.7f);
            else if (co == Condition.Sealant)
                val = Lerp(val, 0.92f, Sat((1f - Quart(lx / (0.22f * tw)) - Quart(below / 0.75f)) * 3f) * 0.5f);
            else
                val = Fill(val, co, Sat((1f - Quart(lx / (0.29f * tw)) - Quart(below / (g.Anterior ? 1.7f : 2.5f))) * 6f), 1f, grain);
        }
        for (var side = 0; side < 2; side++)
        {
            if ((side == 0 ? mesial : distal) is not { } c) continue;
            // Distance in from the mesial (lx negative) or distal (lx positive) outline.
            var inward = side == 0 ? lx + hw : hw - lx;
            if (c == Condition.Caries)
                val *= 1f - 0.56f * Sat((1f - Sq(inward / 1.8f) - Sq((ly - 0.47f * ch) / 1.2f)) * 1.7f);
            else if (c == Condition.Sealant)
                continue;
            else if (g.Anterior)
                val = Fill(val, c, Sat((1f - Sq(inward / (0.3f * tw)) - Sq((ly - 0.42f * ch) / (0.25f * ch))) * 5f), 1f, grain);
            else
                val = Fill(val, c, Sat((1f - Quart(inward / (0.36f * tw)) - Quart(below / 3.9f)) * 6f), 1f, grain);
        }
        if (buccal is { } cb)
        {
            if (cb == Condition.Caries)
                val *= 1f - 0.32f * Sat((1f - Sq(lx / 1.4f) - Sq((ly - 0.7f * ch) / 1.15f)) * 1.6f);
            else if (cb != Condition.Sealant)
                val = Fill(val, cb, Sat((1f - Sq(lx / (0.25f * tw)) - Sq((ly - 0.68f * ch) / 1.45f)) * 4f), 0.7f, grain);
        }
        if (lingual is { } cl)
        {
            if (cl == Condition.Caries)
                val *= 1f - 0.28f * Sat((1f - Sq((lx - 0.08f * tw) / 1.3f) - Sq((ly - 0.5f * ch) / 1.1f)) * 1.6f);
            else if (cl != Condition.Sealant)
                val = Fill(val, cl, Sat((1f - Sq((lx - 0.07f * tw) / (0.2f * tw)) - Sq((ly - 0.44f * ch) / 1.3f)) * 4f), 0.6f, grain);
        }
        return val;
    }

    private static float Fill(float val, Condition material, float mask, float strength, int grain)
    {
        if (mask <= 0f) return val;
        return material == Condition.Amalgam
            ? Lerp(val, MetalTone - 0.02f * Hash(grain), mask * strength)
            : Lerp(val, CompositeTone, mask * strength * 0.92f);
    }

    private static float Sq(float v) => v * v;
    private static float Quart(float v) => v * v * v * v;

    // ───────────────────────────── Finishing ─────────────────────────────

    private static readonly string[] LetterR = { "11110", "10001", "10001", "11110", "10100", "10010", "10001" };
    private static readonly string[] LetterL = { "10000", "10000", "10000", "10000", "10000", "10000", "11111" };

    /// <summary>The small radiopaque letter that tells the patient's right from left.</summary>
    private static void SideMarker(float[] lum, int w, int h, char letter, float nx, float ny)
    {
        var rows = letter == 'R' ? LetterR : LetterL;
        var s = Math.Max(1, w / 300);
        var x0 = (int)(nx * w);
        var y0 = (int)(ny * h);
        for (var r = 0; r < 7; r++)
        for (var c = 0; c < 5; c++)
        {
            if (rows[r][c] != '1') continue;
            for (var dy = 0; dy < s; dy++)
            for (var dx = 0; dx < s; dx++)
            {
                var x = x0 + c * s + dx;
                var y = y0 + r * s + dy;
                if (x >= 0 && x < w && y >= 0 && y < h) lum[y * w + x] = Math.Max(lum[y * w + x], 0.82f);
            }
        }
    }

    /// <summary>Softens, adds film grain and a vignette, and converts to bytes.</summary>
    private static byte[] Develop(float[] lum, int w, int h, int seed, float vignette)
    {
        Soften(lum, w, h);
        var px = new byte[w * h];
        var exposure = 0.96f + 0.08f * Hash(seed + 9);
        var cx = 0.5f + (Hash(seed + 10) - 0.5f) * 0.08f;
        var cy = 0.5f + (Hash(seed + 11) - 0.5f) * 0.08f;
        var vx = new float[w];
        for (var x = 0; x < w; x++) vx[x] = Sq((x / (float)w - cx) * 1.25f);
        var n = unchecked((uint)(seed * 2654435761u + 12345u)) | 1u;
        var corner = Math.Min(w, h) * 0.035f;
        for (var y = 0; y < h; y++)
        {
            var vy = Sq((y / (float)h - cy) * 1.25f);
            var o = y * w;
            // Distance to the nearest horizontal edge, for the rounded film corners.
            var ey = Math.Min(y, h - 1 - y);
            for (var x = 0; x < w; x++)
            {
                n ^= n << 13;
                n ^= n >> 17;
                n ^= n << 5;
                var grain = ((n & 0xFFFF) / 65536f - 0.5f) * 0.05f;
                var v = lum[o + x] * exposure * (1f - vignette * (vx[x] + vy) * 2f) + grain;
                var ex = Math.Min(x, w - 1 - x);
                if (ex < corner && ey < corner)
                {
                    var dd = MathF.Sqrt(Sq(corner - ex) + Sq(corner - ey));
                    v *= Sat((corner - dd) / 1.5f + 0.5f);
                }
                px[o + x] = (byte)(v <= 0f ? 0 : v >= 1f ? 255 : (int)(v * 255f + 0.5f));
            }
        }
        return px;
    }
}
